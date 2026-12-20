using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Actual persisted meter using coordinated accepted location updates.
/// All writes share fleet/location locks; start/completion additionally hold
/// the trip lock. Missing continuity, policy changes or invalid geometry never
/// bill a metered fare: they fall back to the booked estimate. No historical GPS
/// copy, maps estimate or client price accepted.</summary>
public sealed class TripMeteringAuthority(NuqlaDbContext db,TimeProvider clock,MeteredTripPolicy policy,
    IDispatchAcceptanceFence fence,IPickupLocationReadFence location):ITripCompletionAuthority
{
    private bool FreshEndpoint(LocationObservation? observation,GeoCoordinate endpoint,DateTimeOffset now)=>
        observation is not null&&observation.RecordedAt<=now&&
        now-observation.RecordedAt<=TimeSpan.FromSeconds(policy.MaximumGapSeconds)&&
        observation.AccuracyMeters<=policy.MaximumAccuracyMeters&&
        observation.Point.DistanceMetersTo(endpoint)+observation.AccuracyMeters<=policy.EndpointRadiusMeters;

    internal async Task StageStartAsync(AuthenticatedActor actor,TripLifecycle trip,CancellationToken ct)
    {
        policy.Validate();
        await new TripDispatchParticipant(db,clock).RequireTripLockAsync(trip.Id,ct);
        var duties=new EfFleetDutyStore(db);
        await duties.RequireDispatchTransactionAsync(ct);
        var duty=(await duties.ReadAsync(actor.Id,ct)).Snapshot;
        if(actor.Role!="captain"||trip.CaptainId!=actor.Id||trip.PaymentMethodId!=InitialCashPolicy.MethodId||
            trip.Status!=TripLifecycleStatus.InProgress||trip.StartedAt is not {} started||
            duty.State!=DutyState.Busy||duty.AssignedTrip!=trip.Id||duty.VehicleId is not {} vehicle)
            throw Conflict();
        await fence.AcquireLocationAsync(actor.Id,ct);
        var anchor=await location.LockLatestAsync(actor.Id,ct);
        if(!FreshEndpoint(anchor,trip.PickupPoint,started)||anchor!.RecordedAt<trip.AssignedAt)
            throw Conflict();
        if(await db.Set<TripMeter>().AnyAsync(m=>m.TripId==trip.Id,ct))throw Conflict();
        db.Add(new TripMeter(trip,vehicle,policy.Id,policy.Version,policy.Fingerprint(),anchor));
    }

    internal async Task StageObservationAsync(AuthenticatedActor actor,LocationObservation? previous,
        LocationObservation accepted,CancellationToken ct)
    {
        policy.Validate();
        var duties=new EfFleetDutyStore(db);
        await duties.RequireDispatchTransactionAsync(ct);
        await new TrackingRepository(db).RequireWriteTransactionAsync(actor.Id,ct);
        var duty=(await duties.ReadAsync(actor.Id,ct)).Snapshot;
        if(duty.State!=DutyState.Busy||duty.AssignedTrip is not {} id)return;
        var trip=await db.Set<TripLifecycle>().AsNoTracking().SingleOrDefaultAsync(t=>t.Id==id&&
            t.CaptainId==actor.Id&&t.Status==TripLifecycleStatus.InProgress,ct);
        if(trip is null)return;
        var meter=await db.Set<TripMeter>().SingleOrDefaultAsync(m=>m.TripId==id,ct);
        if(meter is null||meter.SealedAt is not null)return; // legacy/non-metered trip
        if(meter.TripVersion!=trip.Version||meter.CaptainId!=actor.Id||meter.VehicleId!=duty.VehicleId||
            meter.PolicyId!=policy.Id||meter.PolicyVersion!=policy.Version||meter.PolicyHash!=policy.Fingerprint())
        {meter.Invalidate();return;}
        // The coordinated tracking service already checked accepted timestamps
        // and sequence. Continuity with the last persisted meter is separate.
        meter.Observe(previous,accepted,policy.MaximumGapSeconds,policy.MaximumAccuracyMeters,
            policy.MaximumSpeedMetersPerSecond,policy.MaximumDurationSeconds,policy.MaximumSamples);
    }

    public async Task<MeteredCompletionEvidence?> ReadApprovedMeteredAsync(AuthenticatedActor actor,Guid tripId,
        long tripVersion,Guid vehicleId,CancellationToken ct)=>
        await ReadCompletionAsync(actor,tripId,tripVersion,vehicleId,ct) is {Basis:TripFareBasis.Metered} result
            ? result.Metered : null;

    /// <summary>The captain completes only at the destination with a fresh fix. A meter that
    /// still holds seals and prices the trip; a meter that was invalidated (implausible jump,
    /// poor accuracy, sample cap, duration limit, broken sequence or changed policy) gives way
    /// to the booked estimate instead of trapping the trip.</summary>
    public async Task<TripCompletionEvidence?> ReadCompletionAsync(AuthenticatedActor actor,Guid tripId,
        long tripVersion,Guid vehicleId,CancellationToken ct)
    {
        policy.Validate();
        await new TripDispatchParticipant(db,clock).RequireTripLockAsync(tripId,ct);
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        var trip=await db.Set<TripLifecycle>().SingleOrDefaultAsync(t=>t.Id==tripId&&t.CaptainId==actor.Id,ct);
        var meter=await db.Set<TripMeter>().SingleOrDefaultAsync(m=>m.TripId==tripId,ct);
        if(actor.Role!="captain"||trip is null||trip.Version!=tripVersion||trip.PaymentMethodId!=InitialCashPolicy.MethodId||
            trip.Status!=TripLifecycleStatus.InProgress||meter is null||meter.SealedAt is not null||
            meter.CaptainId!=actor.Id||meter.VehicleId!=vehicleId||meter.TripVersion!=tripVersion)
            return null;
        await fence.AcquireLocationAsync(actor.Id,ct);
        var latest=await location.LockLatestAsync(actor.Id,ct);
        var now=clock.GetUtcNow();
        if(!FreshEndpoint(latest,trip.DestinationPoint,now))return null;
        if(!meter.Invalidated&&(meter.PolicyId!=policy.Id||meter.PolicyVersion!=policy.Version||
            meter.PolicyHash!=policy.Fingerprint()||latest!.Sequence!=meter.LastSequence||
            latest.RecordedAt!=meter.LastRecordedAt||now-meter.StartedAt>TimeSpan.FromSeconds(policy.MaximumDurationSeconds)))
            meter.Invalidate();
        if(!meter.Invalidated)
        {
            try{return TripCompletionEvidence.FromMeter(meter.Seal(trip,latest!,policy.PeakApplies,now));}
            catch(InvalidOperationException){meter.Invalidate();}
        }
        return Estimate(meter);
    }

    /// <summary>A trip is stuck when its meter is invalidated, or when the captain's latest
    /// accepted fix (or the lack of any) is older than StaffCompletionAfterSeconds.</summary>
    public async Task<TripCompletionEvidence?> ReadStuckAsync(Guid tripId,long tripVersion,Guid captainId,CancellationToken ct)
    {
        policy.Validate();
        await new TripDispatchParticipant(db,clock).RequireTripLockAsync(tripId,ct);
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        var trip=await db.Set<TripLifecycle>().SingleOrDefaultAsync(t=>t.Id==tripId&&t.CaptainId==captainId,ct);
        if(trip is null||trip.Version!=tripVersion||trip.PaymentMethodId!=InitialCashPolicy.MethodId||
            trip.Status!=TripLifecycleStatus.InProgress)return null;
        var meter=await db.Set<TripMeter>().SingleOrDefaultAsync(m=>m.TripId==tripId,ct);
        if(meter is not null&&(meter.SealedAt is not null||meter.CaptainId!=captainId))return null;
        await fence.AcquireLocationAsync(captainId,ct);
        var latest=await location.LockLatestAsync(captainId,ct);
        var now=clock.GetUtcNow();
        var silent=latest is null||now-latest.RecordedAt>TimeSpan.FromSeconds(policy.StaffCompletionAfterSeconds);
        if(meter?.Invalidated!=true&&!silent)return null;
        // The meter did not set this fare; it is closed for good.
        if(meter is {Invalidated:false})meter.Invalidate();
        return Estimate(meter);
    }

    private static TripCompletionEvidence Estimate(TripMeter? meter)=>
        TripCompletionEvidence.AtEstimate(meter?.PolicyId,(meter?.DistanceMillimeters??0)/1000);

    private static AppFault Conflict()=>new(409,"state_conflict","قياسات موقع الرحلة غير مكتملة أو غير موثوقة");
}
