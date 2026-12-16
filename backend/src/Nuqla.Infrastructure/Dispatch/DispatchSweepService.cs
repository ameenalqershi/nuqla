using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Trips;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Dispatch;

/// <summary>One bounded internal sweep. Fleet discovery and route evidence
/// happen before the write lock. Each issuance is independently revalidated
/// and committed. No assumed scheduling cadence, provider fallback or fake
/// assignment. Caller supplies the next cursor and configured policy.</summary>
public sealed class DispatchSweepService(NuqlaDbContext db,TimeProvider clock,
    ITripDispatchParticipant trips,FleetDispatchService fleet,IFleetGeography geography,
    DispatchOfferIssuanceParticipant issuance,IDispatchAcceptanceFence fence,DispatchBatchPolicy policy)
{
    public sealed record Batch(int Issued,int Skipped,Guid? NextCursor);
    public async Task<Batch> IssuePageAsync(Guid tripId,Guid? after,CancellationToken ct)
    {
        policy.Validate();
        if(tripId==Guid.Empty || after==Guid.Empty)throw AppFault.Invalid("بيانات التخصيص غير صالحة");
        if(db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Dispatch sweep owns clean transactions.");
        db.ChangeTracker.Clear();
        var facts=await trips.ReadDispatchableAsync(tripId,ct);
        if(facts is null)return new(0,0,null);
        var old=await History(tripId,facts.Version,ct);
        var page=await fleet.FindCandidatesWithEvidenceAsync(new EfUnitOfWork(db),facts.CategoryId,
            facts.Passengers,after,policy.Issuance.ScanLimit,policy.Issuance.PresenceLimit,ct);
        var issued=0;var skipped=0;
        foreach(var candidate in page.Candidates)
        {
            if(candidate.CaptainId==facts.RiderId || !await ReassignmentOfferGuard.AllowsAsync(db,tripId,facts.Version,candidate.CaptainId,clock.GetUtcNow(),ct) || !CanIssue(old,candidate,out _)){skipped++;continue;}
            // No business transaction is held over Maps/provider calls.
            var estimate=await geography.GetPickupEstimateAsync(candidate.CaptainId,facts.CanonicalPickup,ct);
            if(estimate is null){skipped++;continue;}
            try
            {
                await using var tx=await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId),ct);
                var current=await trips.ReadDispatchableAsync(tripId,ct);
                if(current is null || current.Version!=facts.Version)return new(issued,skipped,null);
                var history=await History(tripId,facts.Version,ct);
                if(!await ReassignmentOfferGuard.AllowsAsync(db,tripId,facts.Version,candidate.CaptainId,clock.GetUtcNow(),ct)||!CanIssue(history,candidate,out var previousId)){skipped++;continue;}
                await issuance.StageIssueAsync(tripId,facts.Version,candidate,estimate,after,policy.Issuance,ct,previousId);
                await tx.CommitAsync(ct);
                issued++;
            }
            catch(AppFault fault) when(fault.Status is 404 or 409 or 412){skipped++;}
            finally{db.ChangeTracker.Clear();}
        }
        return new(issued,skipped,page.NextCursor);
    }

    private Task<List<DispatchOffer>> History(Guid tripId,long version,CancellationToken ct)=>
        db.Set<DispatchOffer>().AsNoTracking().Where(o=>o.TripId==tripId&&o.TripVersion==version).ToListAsync(ct);
    private bool CanIssue(List<DispatchOffer> history,FleetCandidate candidate,out Guid? previousId)
    {
        previousId=null;
        var own=history.Where(o=>o.CaptainId==candidate.CaptainId).ToArray();
        if(own.Length==0)return history.Select(o=>o.CaptainId).Distinct().Count()<policy.MaximumOffersPerRevision;
        if(own.Length>policy.MaximumRenewalsPerCaptain||own.Any(o=>o.State is DispatchOfferState.Accepted or DispatchOfferState.Rejected or DispatchOfferState.Expired))
            return false;
        var pending=own.SingleOrDefault(o=>o.State==DispatchOfferState.Pending);
        if(pending is null||pending.VehicleId!=candidate.VehicleId||pending.DutyVersion>=candidate.DutyVersion||
            !pending.IsAvailableTo(candidate.CaptainId,clock.GetUtcNow()))return false;
        previousId=pending.Id;return true;
    }

    // Maintenance uses the same trip->sorted offers lock order as acceptance
    // and cancellation; expiration never changes trip or fleet assignment.
    public async Task<int> ExpireAsync(Guid tripId,CancellationToken ct)
    {
        if(tripId==Guid.Empty)throw AppFault.Invalid("معرف الرحلة غير صالح");
        if(db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Dispatch expiry owns a clean transaction.");
        db.ChangeTracker.Clear();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId),ct);
        var now=clock.GetUtcNow();
        var due=await db.Set<DispatchOffer>().Where(o=>o.TripId==tripId &&
            o.State==DispatchOfferState.Pending&&o.ExpiresAt<=now).OrderBy(o=>o.Id).Take(100).ToListAsync(ct);
        if(due.Count==0)return 0;
        await fence.AcquireOffersAsync(tripId,due.Select(o=>o.Id).Order().ToArray(),ct);
        foreach(var offer in due)offer.Expire(offer.Version,now);
        await tx.CommitAsync(ct);
        return due.Count;
    }
}
