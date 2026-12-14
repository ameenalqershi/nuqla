using Nuqla.Application.Common;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

/// <summary>Database-only final GPS and zone evidence check for a trusted pickup
/// estimate. Caller owns READ COMMITTED transaction and acquires locks in
/// fleet:eligibility -> geography:zones -> captain-location:{id} order.
/// Never calls road providers or commits. Does not authorize an assignment.
/// Caller must not stage location/zone changes after validation.</summary>
public interface IPickupLocationCommitGuard
{
    Task RequireCurrentAsync(PickupEstimate estimate, GeoCoordinate canonicalPickup, CancellationToken ct);
}

public interface IPickupLocationReadFence
{
    Task<LocationObservation?> LockLatestAsync(Guid captainId, CancellationToken ct);
}

internal sealed record PickupLocationEvidence(Guid CaptainId, LocationObservation Observation,
    GeoCoordinate Pickup, ServiceZone CaptainZone, ServiceZone PickupZone, RoadRouteMetrics Metrics);

public sealed class PickupLocationCommitGuard(IPickupLocationReadFence locationFence,
    IZoneCatalogReadFence zoneFence, IZoneRepository zones, LocationAcceptancePolicy policy,
    TimeProvider clock) : IPickupLocationCommitGuard
{
    public async Task RequireCurrentAsync(PickupEstimate estimate, GeoCoordinate canonicalPickup, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        var evidence=estimate.CommitEvidence;
        if(evidence is null || estimate.CaptainId==Guid.Empty || estimate.CaptainId!=evidence.CaptainId ||
            evidence.Pickup!=canonicalPickup || estimate.ZoneId!=evidence.CaptainZone.Id ||
            estimate.ZoneVersion!=evidence.CaptainZone.Version ||
            estimate.LocationSequence!=evidence.Observation.Sequence ||
            estimate.LocationRecordedAt!=evidence.Observation.RecordedAt ||
            estimate.DistanceMeters!=evidence.Metrics.DistanceMeters ||
            estimate.DurationSeconds!=evidence.Metrics.DurationSeconds ||
            estimate.CalculatedAt!=evidence.Metrics.CalculatedAt) throw Conflict();
        await zoneFence.RequireAsync(ct);
        var latest=await locationFence.LockLatestAsync(estimate.CaptainId,ct);
        if(latest is null || latest!=evidence.Observation) throw Conflict();
        var matches=await ServiceZoneResolver.FindUniqueAsync(zones,[evidence.Observation.Point,canonicalPickup],ct);
        if(!ServiceZoneResolver.SameEvidence(evidence.CaptainZone,matches[0]) ||
           !ServiceZoneResolver.SameEvidence(evidence.PickupZone,matches[1])) throw Conflict();
        var now=clock.GetUtcNow();
        if(latest.RecordedAt>now || policy.Evaluate(latest,now)!=LocationDecision.Accepted ||
            estimate.CalculatedAt<latest.RecordedAt || estimate.CalculatedAt>now ||
            now-estimate.CalculatedAt>policy.MaximumAge) throw Conflict();
    }
    private static AppFault Conflict()=>new(409,"state_conflict","تغير موقع الكابتن أو منطقة الخدمة؛ أعد التحقق");
}
