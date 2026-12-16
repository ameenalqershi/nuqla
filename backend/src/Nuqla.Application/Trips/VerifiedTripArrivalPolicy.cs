using Nuqla.Application.Dispatch;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Trips;

/// <summary>Explicit geofence policy. Accuracy is conservatively included in
/// the radius, not ignored. Accepted device GPS is not hardware attestation.</summary>
public sealed record VerifiedTripArrivalPolicy(Guid Id,long Version,double RadiusMeters)
{
    public void Validate()
    {
        if(Id==Guid.Empty||Version<1||!double.IsFinite(RadiusMeters)||RadiusMeters<=0||RadiusMeters>1000)
            throw new ArgumentException("Explicit arrival geofence required.");
    }
}

public sealed class VerifiedTripArrivalAuthority(IDispatchAcceptanceFence fence,IPickupLocationReadFence location,
    IZoneCatalogReadFence zoneFence,IZoneRepository zones,LocationAcceptancePolicy freshness,
    VerifiedTripArrivalPolicy policy,TimeProvider clock):ITripArrivalAuthority
{
    public async Task<bool> CanArriveAsync(AuthenticatedActor actor,TripArrivalFacts facts,CancellationToken ct)
    {
        policy.Validate();
        if(actor.Role!="captain"||actor.Id!=facts.CaptainId||actor.Id==Guid.Empty||
            facts.TripId==Guid.Empty||facts.VehicleId==Guid.Empty||facts.TripVersion<1||facts.DutyVersion<1)
            return false;
        await fence.AcquireLocationAsync(actor.Id,ct);
        await zoneFence.RequireAsync(ct);
        var observation=await location.LockLatestAsync(actor.Id,ct);
        var now=clock.GetUtcNow();
        if(observation is null||observation.RecordedAt<facts.AssignedAt||observation.RecordedAt>now||
            freshness.Evaluate(observation,now)!=LocationDecision.Accepted||
            observation.Point.DistanceMetersTo(facts.CanonicalPickup)+observation.AccuracyMeters>policy.RadiusMeters)
            return false;
        var matches=await ServiceZoneResolver.FindUniqueAsync(zones,[observation.Point,facts.CanonicalPickup],ct);
        now=clock.GetUtcNow();
        return matches[0] is {Enabled:true} current && matches[1] is {Enabled:true} pickup &&
            current.Id==pickup.Id && observation.RecordedAt<=now &&
            freshness.Evaluate(observation,now)==LocationDecision.Accepted;
    }
}
