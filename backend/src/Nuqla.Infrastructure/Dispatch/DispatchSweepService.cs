using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Trips;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Geography;
using StoredQuote=Nuqla.Domain.Pricing.FareQuote;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Dispatch;

/// <summary>One bounded internal sweep. Fleet discovery and route evidence
/// happen before the write lock. Each issuance is independently revalidated
/// and committed. No assumed scheduling cadence, provider fallback or fake
/// assignment. Caller supplies the next cursor and configured policy.</summary>
public sealed class DispatchSweepService(NuqlaDbContext db,TimeProvider clock,
    ITripDispatchParticipant trips,FleetDispatchService fleet,IFleetGeography geography,
    DispatchOfferIssuanceParticipant issuance,IDispatchAcceptanceFence fence,DispatchBatchPolicy policy,
    DispatchRuleService settings)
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
        var rules=(await settings.CurrentAsync(ct)).Values;
        var issuancePolicy=policy.Issuance with{OfferLifetime=TimeSpan.FromSeconds(rules.OfferTimeoutSeconds)};
        var old=await History(tripId,facts.Version,ct);
        var page=await fleet.FindCandidatesWithEvidenceAsync(new EfUnitOfWork(db),facts.CategoryId,
            facts.Passengers,after,issuancePolicy.ScanLimit,issuancePolicy.PresenceLimit,ct);
        var open=new Dictionary<Guid,FleetCandidate>();
        foreach(var candidate in page.Candidates)
            if(candidate.CaptainId!=facts.RiderId&&CanIssue(old,candidate,rules.MaxAttempts,out _)&&
                await ReassignmentOfferGuard.AllowsAsync(db,tripId,facts.Version,candidate.CaptainId,clock.GetUtcNow(),ct))
                open.Add(candidate.CaptainId,candidate);
        var issued=0;
        foreach(var (candidate,estimate) in await SelectAsync(tripId,open,old,facts.CanonicalPickup,rules,ct))
        {
            try
            {
                await using var tx=await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId),ct);
                var current=await trips.ReadDispatchableAsync(tripId,ct);
                if(current is null || current.Version!=facts.Version)return new(issued,page.Candidates.Count-issued,null);
                var history=await History(tripId,facts.Version,ct);
                if(!await ReassignmentOfferGuard.AllowsAsync(db,tripId,facts.Version,candidate.CaptainId,clock.GetUtcNow(),ct)||
                    !CanIssue(history,candidate,rules.MaxAttempts,out var previousId))continue;
                await issuance.StageIssueAsync(tripId,facts.Version,candidate,estimate,after,issuancePolicy,ct,previousId);
                await tx.CommitAsync(ct);
                issued++;
            }
            catch(AppFault fault) when(fault.Status is 404 or 409 or 412){}
            finally{db.ChangeTracker.Clear();}
        }
        return new(issued,page.Candidates.Count-issued,page.NextCursor);
    }

    /// <summary>The captains to offer now, best first. The order by straight line, rating and
    /// recent trips decides whose road time is asked for, because each question costs money
    /// and time; the road answers then decide. No transaction is held over provider calls.</summary>
    private async Task<IReadOnlyList<(FleetCandidate,PickupEstimate)>> SelectAsync(Guid tripId,Dictionary<Guid,FleetCandidate> open,
        List<DispatchOffer> history,GeoCoordinate pickup,DispatchRuleValues rules,CancellationToken ct)
    {
        var offered=history.Select(o=>o.CaptainId).ToHashSet();
        var ids=open.Keys.ToArray();
        var places=(await db.Set<CaptainLocationRow>().AsNoTracking().Where(l=>ids.Contains(l.CaptainId)).ToListAsync(ct))
            .ToDictionary(l=>l.CaptainId,l=>new GeoCoordinate(l.Latitude,l.Longitude));
        var now=clock.GetUtcNow();
        var homeward=await db.Set<FleetDutyRecord>().AsNoTracking().Where(d=>ids.Contains(d.CaptainId)&&d.HomeUntil>now).ToListAsync(ct);
        if(homeward.Count>0)
        {
            var route=(await db.Set<StoredQuote>().AsNoTracking().SingleOrDefaultAsync(q=>q.ConsumedBookingId==tripId,ct))?.RouteEvidence;
            foreach(var duty in homeward)
                if(route is null||!places.TryGetValue(duty.CaptainId,out var captain)||
                    !HomewardRule.Suits(captain,new(duty.HomeLatitude!.Value,duty.HomeLongitude!.Value),new(route.DestinationLatitude,route.DestinationLongitude)))
                    open.Remove(duty.CaptainId);
        }
        ids=[..open.Keys];
        var distances=places.Where(p=>open.ContainsKey(p.Key)).ToDictionary(p=>p.Key,p=>pickup.DistanceMetersTo(p.Value));
        var ratings=await db.Set<TripParticipantRating>().AsNoTracking().Where(r=>ids.Contains(r.RecipientId)&&r.ActorRole=="rider")
            .GroupBy(r=>r.RecipientId).Select(g=>new{Captain=g.Key,Score=g.Average(r=>(double)r.Score)}).ToDictionaryAsync(r=>r.Captain,r=>r.Score,ct);
        var since=now-TimeSpan.FromDays(1);
        var recent=await db.Set<DispatchOffer>().AsNoTracking().Where(o=>ids.Contains(o.CaptainId)&&o.State==DispatchOfferState.Accepted&&o.ResolvedAt>=since)
            .GroupBy(o=>o.CaptainId).Select(g=>new{Captain=g.Key,Count=g.Count()}).ToDictionaryAsync(r=>r.Captain,r=>r.Count,ct);
        DispatchCandidateFacts Facts(Guid id,double eta,double distance)=>
            new(id,eta,distance,ratings.TryGetValue(id,out var score)?score:null,recent.GetValueOrDefault(id));

        var chosen=new List<(FleetCandidate,PickupEstimate)>();
        // A captain who already holds this offer only needs it refreshed and takes no new place.
        foreach(var id in ids.Where(offered.Contains))
            if(await geography.GetPickupEstimateAsync(id,pickup,ct) is {} estimate)chosen.Add((open[id],estimate));
        var free=rules.MaxAttempts-offered.Count;
        if(free<1)return chosen;
        var near=DispatchRanking.Order([..distances.Where(d=>!offered.Contains(d.Key)&&d.Value<=rules.RadiusMeters)
            .Select(d=>Facts(d.Key,d.Value/DispatchRanking.MetersPerSecond,d.Value))],rules);
        var estimates=new Dictionary<Guid,PickupEstimate>();
        var started=clock.GetTimestamp();
        foreach(var candidate in near)
        {
            if(estimates.Count>=free+ExtraEstimates||estimates.Count>0&&clock.GetElapsedTime(started)>EstimateWindow)break;
            if(await geography.GetPickupEstimateAsync(candidate.CaptainId,pickup,ct) is {} estimate)estimates.Add(candidate.CaptainId,estimate);
        }
        chosen.AddRange(DispatchRanking.Order([..estimates.Values.Select(e=>Facts(e.CaptainId,e.DurationSeconds,e.DistanceMeters))],rules)
            .Take(free).Select(c=>(open[c.CaptainId],estimates[c.CaptainId])));
        return chosen;
    }
    private const int ExtraEstimates=3;
    // The scheduler's time budget also has to cover storing the offers.
    private static readonly TimeSpan EstimateWindow=TimeSpan.FromMilliseconds(400);

    private Task<List<DispatchOffer>> History(Guid tripId,long version,CancellationToken ct)=>
        db.Set<DispatchOffer>().AsNoTracking().Where(o=>o.TripId==tripId&&o.TripVersion==version).ToListAsync(ct);
    private bool CanIssue(List<DispatchOffer> history,FleetCandidate candidate,int maximum,out Guid? previousId)
    {
        previousId=null;
        var own=history.Where(o=>o.CaptainId==candidate.CaptainId).ToArray();
        if(own.Length==0)return history.Select(o=>o.CaptainId).Distinct().Count()<maximum;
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
