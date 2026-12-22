using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Advisory replacement candidates for one exactly granted trip.
/// Nothing is reserved: reassignment revalidates every fact under its own
/// locks. No lock is held over the route provider, and the live grant and the
/// trip revision are checked again before any captain is disclosed.</summary>
public sealed class TripCandidateService(NuqlaDbContext db,TimeProvider clock,
    TripReassignmentPolicy policy,DispatchBatchPolicy dispatch,FleetDispatchService fleet,IFleetGeography geography)
{
    private const string Permission="dsp-01.listDispatchCandidates";
    /// <summary>The widest search the dispatch rules allow. A captain beyond it is in another city.</summary>
    private const double FarthestMeters=50_000;

    public async Task<DispatchCandidatePage> ListAsync(AuthenticatedActor actor,Guid id,string? cursor,
        int limit,CancellationToken ct)
    {
        policy.Validate();dispatch.Validate();
        if(actor.Role!="control"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(id==Guid.Empty||limit is <1 or >100)throw AppFault.Invalid("معايير البحث غير صالحة");
        Guid? after=null;
        if(cursor is not null)
        {
            if(!Guid.TryParseExact(cursor,"N",out var marker)||marker==Guid.Empty)
                throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            after=marker;
        }
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Candidate read owns clean transactions.");
        db.ChangeTracker.Clear();
        TripLifecycle trip;HashSet<Guid> excluded;
        await using(var preflight=await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(id),ct))
        {
            trip=await ReadAsync(actor,id,ct);
            var released=await db.Set<TripAssignmentRelease>().AsNoTracking().Where(r=>r.TripId==id)
                .Select(r=>r.PreviousCaptainId).ToListAsync(ct);
            if(released.Count>=policy.MaximumReleases)throw Conflict();
            excluded=[..released,trip.CaptainId!.Value,trip.RiderId];
        }
        // Reassignment requires the booked category revision; do not offer
        // choices that the command must then refuse.
        if((await fleet.ResolveCategoryAsync(trip.CategoryId,trip.Passengers,ct)).Version!=trip.CategoryVersion)
            throw Conflict();
        var page=await fleet.FindCandidatesWithEvidenceAsync(new EfUnitOfWork(db),trip.CategoryId,trip.Passengers,
            after,dispatch.Issuance.ScanLimit,dispatch.Issuance.PresenceLimit,ct);
        var scanned=page.Candidates.Select(c=>c.CaptainId).ToArray();
        var near=(await db.Set<CaptainLocationRow>().AsNoTracking().Where(l=>scanned.Contains(l.CaptainId)).ToListAsync(ct))
            .Where(l=>trip.PickupPoint.DistanceMetersTo(new(l.Latitude,l.Longitude))<=FarthestMeters).Select(l=>l.CaptainId).ToHashSet();
        var estimates=new List<PickupEstimate>();
        Guid? next=page.NextCursor;
        for(var i=0;i<page.Candidates.Count;i++)
        {
            var captain=page.Candidates[i].CaptainId;
            if(excluded.Contains(captain)||!near.Contains(captain))continue;
            if(estimates.Count==limit)
            {
                // Resume after the last scanned row; the next eligible captain
                // is not skipped and provider work stays bounded by the page.
                next=page.Candidates[i-1].CaptainId;
                break;
            }
            try
            {
                if(await geography.GetPickupEstimateAsync(captain,trip.PickupPoint,ct) is {} estimate)estimates.Add(estimate);
            }
            catch(AppFault fault) when(fault.Status==503)
            {
                throw new AppFault(409,"state_conflict","تعذر التحقق من مواقع الكباتن حاليًا؛ أعد المحاولة");
            }
        }
        await using var tx=await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(id),ct);
        if((await ReadAsync(actor,id,ct)).Version!=trip.Version)throw Conflict();
        var ids=estimates.Select(e=>e.CaptainId).ToArray();
        var names=await db.Set<UserAccount>().AsNoTracking()
            .Where(a=>ids.Contains(a.Id)&&a.Role=="captain"&&a.Status=="active")
            .Select(a=>new{a.Id,a.FullName}).ToDictionaryAsync(a=>a.Id,a=>a.FullName,ct);
        // Only verified rider feedback; an unrated captain has no score.
        var ratings=await db.Set<TripParticipantRating>().AsNoTracking()
            .Where(r=>ids.Contains(r.RecipientId)&&r.ActorRole=="rider").GroupBy(r=>r.RecipientId)
            .Select(g=>new{Captain=g.Key,Score=g.Average(r=>(double)r.Score)}).ToDictionaryAsync(r=>r.Captain,r=>r.Score,ct);
        var items=estimates.Where(e=>names.TryGetValue(e.CaptainId,out var name)&&!string.IsNullOrWhiteSpace(name))
            .OrderBy(e=>e.DurationSeconds).ThenBy(e=>e.DistanceMeters).ThenBy(e=>e.CaptainId)
            .Select(e=>new DispatchCandidate(e.CaptainId,names[e.CaptainId]!,e.DurationSeconds,e.DistanceMeters,true,
                ratings.TryGetValue(e.CaptainId,out var score)?Math.Round(score,1,MidpointRounding.AwayFromZero):null))
            .ToArray();
        return new(items,next?.ToString("N"));
    }

    private async Task<TripLifecycle> ReadAsync(AuthenticatedActor actor,Guid id,CancellationToken ct)
    {
        await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,Permission,"trip",id,ct);
        var trip=await db.Set<TripLifecycle>().AsNoTracking().SingleOrDefaultAsync(t=>t.Id==id,ct)??throw AppFault.Missing();
        if(!TripReassignmentService.Releasable(trip)||
            await db.Set<TripStartChallenge>().AnyAsync(c=>c.TripId==id,ct)||
            await db.Set<TripMeter>().AnyAsync(m=>m.TripId==id,ct))throw Conflict();
        return trip;
    }
    private static AppFault Conflict()=>new(409,"state_conflict","لا يمكن إعادة تعيين كابتن لهذه الرحلة في حالتها الحالية");
}
