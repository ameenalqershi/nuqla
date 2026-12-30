using Nuqla.Application.Common;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public sealed class FleetGeographyService(ITrackingRepository tracking, IZoneRepository zones,
    IRoadRouteProvider routes, LocationAcceptancePolicy policy, TimeProvider clock) : IFleetGeography
{
    public async Task<PickupEstimate?> GetPickupEstimateAsync(Guid captainId,
        GeoCoordinate canonicalPickup, CancellationToken ct)
    {
        if (captainId == Guid.Empty) throw AppFault.Invalid("معرف الكابتن غير صالح");
        var observation = await tracking.GetLatestAsync(captainId, ct);
        if (!Fresh(observation)) return null;
        var accepted = observation!;
        ServiceZone?[] matches;
        try
        {
            matches = await ServiceZoneResolver.FindUniqueAsync(zones, [accepted.Point, canonicalPickup], ct);
        }
        catch (AppFault ex) when (ex.Status == 409) { return null; }
        if (matches[0] is not { } zone || matches[1] is null) return null;

        // A road route from a place to itself is empty and the provider answers it as an
        // error, which would hold back the trip from every captain, not only this one.
        var away = accepted.Point.DistanceMetersTo(canonicalPickup);
        var result = away <= AtPickupMeters
            ? new(Math.Max(1, (long)Math.Ceiling(away)), Math.Max(1, (int)Math.Ceiling(away / DispatchRanking.MetersPerSecond)), clock.GetUtcNow())
            : await routes.ComputeAsync(accepted.Point, canonicalPickup, ct);
        if (result.DistanceMeters <= 0 || result.DurationSeconds <= 0)
            throw new AppFault(503, "maps_unavailable", "خدمة تحديد المسار غير متاحة");
        // Check both zone memberships after external route I/O, including a
        // newly overlapping zone. Keep GPS re-read last so a change during
        // either zone scan invalidates this estimate.
        ServiceZone?[] current;
        try
        {
            current = await ServiceZoneResolver.FindUniqueAsync(zones, [accepted.Point, canonicalPickup], ct);
        }
        catch (AppFault ex) when (ex.Status == 409) { return null; }
        if (!ServiceZoneResolver.SameEvidence(zone, current[0]) ||
            !ServiceZoneResolver.SameEvidence(matches[1], current[1])) return null;
        // A changed/stale location cannot be advertised as the latest estimate.
        var latest = await tracking.GetLatestAsync(captainId, ct);
        if (!Fresh(latest) || latest != accepted) return null;
        return new(captainId, zone.Id, zone.Version, accepted.RecordedAt, accepted.Sequence,
            result.DistanceMeters, result.DurationSeconds, result.CalculatedAt)
        {
            CommitEvidence = new(captainId, accepted, canonicalPickup, zone, matches[1]!, result)
        };
    }

    // About the error of a phone's GPS.
    private const double AtPickupMeters = 25;

    private bool Fresh(LocationObservation? value)
    {
        var now = clock.GetUtcNow();
        return value is not null && value.RecordedAt <= now &&
            policy.Evaluate(value, now) == LocationDecision.Accepted;
    }
}
