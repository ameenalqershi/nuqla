using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.CaptainOnboarding;

public sealed record CaptainFilter(Guid? CityId,string? Availability,string? Status,
    Guid? CategoryId,string? DocumentStatus,string? Query);

/// <summary>Scoped control reads of captains and their current documents. Every
/// captain needs an exact live grant. Status is derived from current review
/// evidence, never from a stored label. File links are issued separately.</summary>
public sealed class CaptainDirectoryService(NuqlaDbContext db,TimeProvider clock,
    IFleetDutyStore duties,IFleetCatalogStore catalog,IFleetEligibilitySource eligibility,
    DocumentRequirements documents,Microsoft.AspNetCore.DataProtection.IDataProtectionProvider? protection=null)
{
    private const string ListPermission="cap-01.listCaptains",DocumentsPermission="cap-01.listCaptainDocuments",
        DetailPermission="cap-01.getCaptainById";

    public async Task<CaptainPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,
        CaptainFilter filter,CancellationToken ct)
    {
        Validate(actor,ListPermission,limit);
        var anchor=Cursor(cursor);
        Validate(filter);
        var ids=await ScopeAsync(actor,anchor,limit,filter,ct);
        var page=ids.Take(limit).ToArray();
        var items=new List<Captain>(page.Length);
        foreach(var id in page)
        {
            // One short fleet transaction per captain keeps dispatch responsive
            // and rechecks the grant under the same lock as the projection.
            db.ChangeTracker.Clear();
            await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
            await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,ListPermission,"captain",id,ct);
            var captain=await ObserveAsync(id,ct);
            await tx.CommitAsync(ct);
            // Facts may change after scoping: never return a row outside the filter.
            if(filter.Status is {} status&&captain.Status!=status||
               filter.Availability is {} state&&captain.Availability!=state)continue;
            items.Add(captain);
        }
        return new(items,ids.Count>limit?page[^1].ToString("N"):null);
    }

    public async Task<CaptainDocuments> ListDocumentsAsync(AuthenticatedActor actor,Guid captainId,
        string? cursor,int limit,CancellationToken ct)
    {
        Validate(actor,DocumentsPermission,limit);
        if(captainId==Guid.Empty)throw AppFault.Invalid("معرف الكابتن غير صحيح");
        var after=Cursor(cursor);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,DocumentsPermission,"captain",captainId,ct);
        if(!await db.Set<UserAccount>().AnyAsync(a=>a.Id==captainId&&a.Role=="captain",ct))throw AppFault.Missing();
        var result=await new CurrentCaptainDocuments(db,clock).ReadAsync(captainId,after,limit,ct);
        await tx.CommitAsync(ct);
        return result;
    }

    /// <summary>One granted captain. Acceptance is reported only once real offers
    /// were answered or expired; no payable is inferred from cash trips.</summary>
    public async Task<CaptainAdminSummary> GetAsync(AuthenticatedActor actor,Guid captainId,CancellationToken ct)
    {
        Validate(actor,DetailPermission,1);
        if(captainId==Guid.Empty)throw AppFault.Invalid("معرف الكابتن غير صحيح");
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,DetailPermission,"captain",captainId,ct);
        if(!await db.Set<UserAccount>().AnyAsync(a=>a.Id==captainId&&a.Role=="captain",ct))throw AppFault.Missing();
        var captain=await ObserveAsync(captainId,ct);
        var offers=db.Set<DispatchOffer>().AsNoTracking().Where(o=>o.CaptainId==captainId);
        var accepted=await offers.LongCountAsync(o=>o.State==DispatchOfferState.Accepted,ct);
        var missed=await offers.LongCountAsync(o=>o.State==DispatchOfferState.Rejected||o.State==DispatchOfferState.Expired,ct);
        // Only someone who decides on the identity photo may read the number beside it.
        string? number=null;
        if(protection is not null&&actor.Permissions.Contains("cap-01.reviewDocument",StringComparer.Ordinal)&&
           await db.Set<CaptainRegistrationRecord>().AsNoTracking().Where(r=>r.CaptainId==captainId)
               .Select(r=>r.ProtectedNationalNumber).SingleOrDefaultAsync(ct) is {} stored)
            number=CaptainRegistrationService.Reveal(protection,stored);
        await tx.CommitAsync(ct);
        return new(captain,accepted+missed==0?null:(int)(accepted*10000/(accepted+missed)),NationalNumber:number);
    }

    internal async Task<Captain> ObserveAsync(Guid id,CancellationToken ct)
    {
        var captain=(await new CaptainProjectionReader(db,duties,catalog,eligibility,documents).ObserveAsync(id,ct)).Captain;
        var rating=await db.Set<TripParticipantRating>().AsNoTracking().Where(r=>r.RecipientId==id&&r.ActorRole=="rider")
            .AverageAsync(r=>(double?)r.Score,ct);
        return rating is null?captain:captain with{Rating=Math.Round(rating.Value,1,MidpointRounding.AwayFromZero)};
    }

    private IQueryable<DocumentReview> Latest()=>CurrentCaptainDocuments.Latest(db);

    private async Task<List<Guid>> ScopeAsync(AuthenticatedActor actor,Guid? anchor,int limit,
        CaptainFilter filter,CancellationToken ct)
    {
        var now=clock.GetUtcNow();
        var live=await (from account in db.Set<UserAccount>().AsNoTracking()
            join session in db.Set<LoginSession>().AsNoTracking() on account.Id equals session.ActorId
            where account.Id==actor.Id&&account.Role=="control"&&account.Status=="active"&&
                account.Permissions.Contains(ListPermission)&&session.Id==actor.SessionId&&
                session.RevokedAt==null&&session.UsedAt==null&&session.CreatedAt<=now&&session.AccessExpiresAt>now
            select account.Id).AnyAsync(ct);
        if(!live)throw AppFault.Forbidden();
        var granted=StaffScope.Resources(db,actor.Id,ListPermission,"captain",now);
        var query=db.Set<UserAccount>().AsNoTracking().Where(a=>a.Role=="captain"&&granted.Contains(a.Id));
        if(filter.Status is "approved" or "pending")
        {
            Guid policy=documents.Id;long revision=documents.Version;
            var approved=db.Set<CaptainReviewRevision>().AsNoTracking()
                .Where(r=>r.ApprovedPolicyId==policy&&r.ApprovedPolicyVersion==revision);
            foreach(var kind in documents.CaptainKinds)
                approved=approved.Where(r=>Latest().Any(d=>d.CaptainId==r.CaptainId&&d.VehicleId==null&&
                    d.Kind==kind&&d.State==DocumentReviewState.Approved&&d.ExpiresAt>now));
            var captains=approved.Select(r=>r.CaptainId);
            query=filter.Status=="approved"?query.Where(a=>a.Status=="active"&&captains.Contains(a.Id)):
                query.Where(a=>a.Status=="active"&&!captains.Contains(a.Id));
        }
        else if(filter.Status=="suspended")query=query.Where(a=>a.Status!="active");
        // A rejected document returns the captain to pending; no captain-level rejection is stored.
        else if(filter.Status=="rejected")query=query.Where(a=>false);
        if(filter.Availability is {} availability)
        {
            var state=Enum.Parse<DutyState>(availability,ignoreCase:true);
            var matching=db.Set<FleetDutyRecord>().AsNoTracking();
            query=state==DutyState.Offline?
                query.Where(a=>!matching.Any(d=>d.CaptainId==a.Id&&d.State!=DutyState.Offline)):
                query.Where(a=>matching.Any(d=>d.CaptainId==a.Id&&d.State==state));
        }
        var vehicles=db.Set<RegisteredVehicle>().AsNoTracking();
        if(filter.CityId is {} city)query=query.Where(a=>db.Set<CaptainRegistrationRecord>().Any(r=>r.CaptainId==a.Id&&r.CityId==city));
        if(filter.CategoryId is {} category)query=query.Where(a=>vehicles.Any(v=>v.CaptainId==a.Id&&v.CategoryId==category));
        if(filter.DocumentStatus is {} document)
        {
            var rows=Latest().Where(d=>d.VehicleId==null||
                vehicles.Any(v=>v.Id==d.VehicleId&&v.CaptainId==d.CaptainId&&v.DetailsVersion==d.DetailsVersion));
            rows=document switch
            {
                "approved"=>rows.Where(d=>d.State==DocumentReviewState.Approved&&d.ExpiresAt>now),
                "pending"=>rows.Where(d=>d.State==DocumentReviewState.Pending&&d.ExpiresAt>now),
                "expired"=>rows.Where(d=>(d.State==DocumentReviewState.Approved||d.State==DocumentReviewState.Pending)&&d.ExpiresAt<=now),
                _=>rows.Where(d=>d.State==DocumentReviewState.Rejected||d.State==DocumentReviewState.Revoked),
            };
            query=query.Where(a=>rows.Any(d=>d.CaptainId==a.Id));
        }
        if(filter.Query is {} text)
        {
            var pattern="%"+text.Trim().Replace("\\","\\\\").Replace("%","\\%").Replace("_","\\_")+"%";
            query=query.Where(a=>EF.Functions.ILike(a.FullName,pattern,"\\")||EF.Functions.ILike(a.Phone,pattern,"\\")||
                vehicles.Any(v=>v.CaptainId==a.Id&&EF.Functions.ILike(v.Plate,pattern,"\\")));
        }
        if(anchor is {} previous)
        {
            // The anchor may have left the filter; it must still be in this actor's scope.
            var prior=await db.Set<UserAccount>().AsNoTracking().SingleOrDefaultAsync(a=>a.Id==previous&&
                a.Role=="captain"&&granted.Contains(a.Id),ct)??throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            query=query.Where(a=>a.CreatedAt>prior.CreatedAt||a.CreatedAt==prior.CreatedAt&&a.Id.CompareTo(prior.Id)>0);
        }
        return await query.OrderBy(a=>a.CreatedAt).ThenBy(a=>a.Id).Select(a=>a.Id).Take(limit+1).ToListAsync(ct);
    }

    private static Guid? Cursor(string? cursor)
    {
        if(cursor is null)return null;
        return Guid.TryParseExact(cursor,"N",out var id)&&id!=Guid.Empty?id:throw AppFault.Invalid("مؤشر الصفحة غير صالح");
    }

    private static void Validate(CaptainFilter filter)
    {
        if(filter.CityId==Guid.Empty||filter.CategoryId==Guid.Empty||
           filter.Availability is not (null or "offline" or "online" or "break" or "busy")||
           filter.Status is not (null or "pending" or "approved" or "rejected" or "suspended")||
           filter.DocumentStatus is not (null or "pending" or "approved" or "rejected" or "expired")||
           filter.Query is {} text&&(string.IsNullOrWhiteSpace(text)||text.Length>100||text.Any(char.IsControl)))
            throw AppFault.Invalid("معايير التصفية غير صالحة");
    }

    private void Validate(AuthenticatedActor actor,string permission,int limit)
    {
        if(actor.Role!="control"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty||
           !actor.Permissions.Contains(permission,StringComparer.Ordinal))throw AppFault.Forbidden();
        if(limit is <1 or >100)throw AppFault.Invalid("حد الصفحة غير صالح");
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Captain directory requires a clean transaction.");
        db.ChangeTracker.Clear();
    }
}
