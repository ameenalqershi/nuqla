using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.CaptainOnboarding;

public sealed record CaptainFilter(Guid? CityId,string? Availability,string? Status,
    Guid? CategoryId,string? DocumentStatus,string? Query);
public sealed record CaptainDocuments(DocumentPage Page,long ReviewVersion);

/// <summary>Scoped control reads of captains and their current documents. Every
/// captain needs an exact live grant. Status is derived from current review
/// evidence, never from a stored label. Private files are not disclosed.</summary>
public sealed class CaptainDirectoryService(NuqlaDbContext db,TimeProvider clock,
    IFleetDutyStore duties,IFleetCatalogStore catalog,IFleetEligibilitySource eligibility,
    DocumentRequirements documents)
{
    private const string ListPermission="cap-01.listCaptains",DocumentsPermission="cap-01.listCaptainDocuments";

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
            var captain=(await new CaptainProjectionReader(db,duties,catalog,eligibility,documents).ObserveAsync(id,ct)).Captain;
            var scores=db.Set<TripParticipantRating>().AsNoTracking().Where(r=>r.RecipientId==id&&r.ActorRole=="rider");
            var rating=await scores.AverageAsync(r=>(double?)r.Score,ct);
            await tx.CommitAsync(ct);
            // Facts may change after scoping: never return a row outside the filter.
            if(filter.Status is {} status&&captain.Status!=status||
               filter.Availability is {} state&&captain.Availability!=state)continue;
            items.Add(rating is null?captain:captain with{Rating=Math.Round(rating.Value,1,MidpointRounding.AwayFromZero)});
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
        var vehicle=await catalog.ReadVehicleForCaptainAsync(captainId,ct);
        Guid? vehicleId=vehicle?.Id;long? details=vehicle?.DetailsVersion;
        var current=Latest().Where(d=>d.CaptainId==captainId&&
            (d.VehicleId==null||d.VehicleId==vehicleId&&d.DetailsVersion==details));
        if(after is {} previous)
        {
            var prior=await current.SingleOrDefaultAsync(d=>d.Id==previous,ct)??throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            current=current.Where(d=>d.SubmittedAt>prior.SubmittedAt||d.SubmittedAt==prior.SubmittedAt&&d.Id.CompareTo(prior.Id)>0);
        }
        var rows=await current.OrderBy(d=>d.SubmittedAt).ThenBy(d=>d.Id).Take(limit+1).ToListAsync(ct);
        var version=await db.Set<CaptainReviewRevision>().Where(r=>r.CaptainId==captainId)
            .Select(r=>(long?)r.Version).SingleOrDefaultAsync(ct);
        var now=clock.GetUtcNow();
        await tx.CommitAsync(ct);
        var items=rows.Take(limit).Select(d=>new Document(d.Id,d.Kind,State(d,now),d.ExpiresAt,d.Reason)).ToArray();
        return new(new(items,rows.Count>limit?items[^1].Id.ToString("N"):null),version??0);
    }

    private static string State(DocumentReview d,DateTimeOffset now)=>
        d.State is DocumentReviewState.Rejected or DocumentReviewState.Revoked?"rejected":
        d.ExpiresAt<=now?"expired":d.State==DocumentReviewState.Approved?"approved":"pending";

    // Newest submission per captain, vehicle revision and kind.
    private IQueryable<DocumentReview> Latest()=>db.Set<DocumentReview>().AsNoTracking().Where(d=>
        !db.Set<DocumentReview>().Any(o=>o.CaptainId==d.CaptainId&&o.VehicleId==d.VehicleId&&
            o.DetailsVersion==d.DetailsVersion&&o.Kind==d.Kind&&o.SubmittedAt>d.SubmittedAt));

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
        var granted=db.Set<ResourceGrant>().AsNoTracking().Where(g=>g.ActorId==actor.Id&&
            g.Permission==ListPermission&&g.ResourceKind=="captain"&&g.RevokedAt==null&&g.GrantedAt<=now)
            .Select(g=>g.ResourceId);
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
        // Captain cities are not recorded yet; refuse instead of ignoring the filter.
        if(filter.CityId is not null)throw AppFault.Invalid("تصفية المدينة غير متاحة بعد");
        if(filter.CategoryId==Guid.Empty||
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
