using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Transaction-only zero-fee release from the existing arrived
/// assignment, after elapsed server time and fresh accepted pickup GPS.</summary>
public sealed class TripNoShowService(NuqlaDbContext db,TimeProvider clock,
    ReportedNoShowPolicy policy,PreStartCancellationPolicy cancellation,
    VerifiedTripArrivalPolicy arrivalPolicy,LocationAcceptancePolicy freshness,
    ITripArrivalAuthority arrival,IPickupLocationReadFence location,FleetDispatchService fleet)
{
    public async Task StageAsync(AuthenticatedActor actor,TripLifecycle trip,long version,CancellationToken ct)
    {
        policy.Validate();
        var now=clock.GetUtcNow();
        if(actor.Role!="captain"||trip.CaptainId!=actor.Id||trip.Version!=version||
            !trip.CanCancelBeforeStart||trip.Status!=TripLifecycleStatus.Arrived||trip.ArrivedAt is not {} arrived||
            now<arrived.AddSeconds(policy.MinimumWaitSeconds)||trip.AssignedAt is not {} assigned)
            throw Conflict();
        var duty=(await new EfFleetDutyStore(db).ReadAsync(actor.Id,ct)).Snapshot;
        if(duty.State!=DutyState.Busy||duty.AssignedTrip!=trip.Id||duty.VehicleId is not {} vehicle)
            throw Conflict();
        // Reuse the canonical current GPS + enabled zone authority and its
        // transaction locks. Then read the same locked observation.
        if(!await arrival.CanArriveAsync(actor,new(trip.Id,trip.RiderId,actor.Id,version,
            vehicle,duty.Version,trip.PickupPoint,assigned),ct))throw Conflict();
        var fix=await location.LockLatestAsync(actor.Id,ct);
        now=clock.GetUtcNow();
        if(fix is null||fix.RecordedAt<arrived.AddSeconds(policy.MinimumWaitSeconds)||
            freshness.Evaluate(fix,now)!=LocationDecision.Accepted)throw Conflict();
        await fleet.StageCompletionAsync(actor.Id,trip.Id,duty.Version,cancellation.PresenceLimit,ct);
        now=clock.GetUtcNow();
        if(freshness.Evaluate(fix,now)!=LocationDecision.Accepted)throw Conflict();
        trip.ReportNoShow(version,actor.Id,policy.Id,policy.Version,policy.MinimumWaitSeconds,
            arrivalPolicy.RadiusMeters,fix,now);
    }
    private static AppFault Conflict()=>new(409,"state_conflict","يتطلب بلاغ عدم الحضور انتهاء مدة الانتظار وموقعاً حديثاً عند نقطة الالتقاء");
}
