using Nuqla.Application.Administration;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Geography;

/// <summary>Explicit approved thresholds for pending/available ratio in basis
/// points and maximum age; deliberately no default commercial policy.</summary>
public sealed class FleetDemandReadPolicy
{
    public FleetDemandReadPolicy(TimeSpan maximumAge, int lowBelowBasisPoints,
        int highAtOrAboveBasisPoints, int maximumZones)
    {
        if (maximumAge <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(maximumAge));
        if (lowBelowBasisPoints <= 0 || highAtOrAboveBasisPoints <= lowBelowBasisPoints)
            throw new ArgumentException("Demand thresholds must be positive and ordered.");
        if (maximumZones is < 1 or > 10000) throw new ArgumentOutOfRangeException(nameof(maximumZones));
        MaximumAge = maximumAge;
        LowBelowBasisPoints = lowBelowBasisPoints;
        HighAtOrAboveBasisPoints = highAtOrAboveBasisPoints;
        MaximumZones = maximumZones;
    }
    public TimeSpan MaximumAge { get; }
    public int LowBelowBasisPoints { get; }
    public int HighAtOrAboveBasisPoints { get; }
    public int MaximumZones { get; }

    public string Classify(int available, int pending)
    {
        if (available < 0 || pending < 0) throw new ArgumentOutOfRangeException();
        if (pending == 0) return "low";
        if (available == 0) return "high";
        var scaledPending = (long)pending * 10000;
        if (scaledPending < (long)available * LowBelowBasisPoints) return "low";
        return scaledPending >= (long)available * HighAtOrAboveBasisPoints ? "high" : "balanced";
    }
}

public sealed class FleetDemandService(IFleetDemandAuthority authority, FleetDemandReadPolicy policy,
    TimeProvider clock, IServiceSettings? settings = null)
{
    public async Task<FleetSnapshot> GetFleetSnapshotAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        RequireIdentity(actor);
        if (actor.Role != "control" ||
            !actor.Permissions.Contains("map-01.getFleetSnapshot", StringComparer.Ordinal))
            throw AppFault.Forbidden();
        var (facts, zones) = await ReadAsync(actor, "getFleetSnapshot", null, ct);
        return new(facts.Available, facts.Busy, facts.Offline, zones, facts.ObservedAt);
    }

    public async Task<ZoneDemandMap> GetDemandMapAsync(AuthenticatedActor actor, Guid? cityId, CancellationToken ct)
    {
        RequireIdentity(actor);
        if (actor.Role != "captain") throw AppFault.Forbidden();
        if (cityId == Guid.Empty) throw AppFault.Invalid("معرف المدينة غير صحيح");
        var (facts, zones) = await ReadAsync(actor, "getDemandMap", cityId, ct);
        return new(zones, facts.ObservedAt);
    }

    private async Task<(FleetDemandFacts, ZoneDemand[])> ReadAsync(AuthenticatedActor actor,
        string operation, Guid? cityId, CancellationToken ct)
    {
        var facts = await authority.ReadAsync(actor, operation, cityId, ct) ?? throw AppFault.Missing();
        if (!facts.Complete || facts.Revision < 1 || !Fresh(facts.ObservedAt) ||
            facts.Available < 0 || facts.Busy < 0 || facts.Offline < 0 ||
            facts.Zones is null || facts.Zones.Count > policy.MaximumZones)
            throw Conflict();

        var levels = await settings.ApplyAsync(policy, ct);
        var seen = new HashSet<Guid>();
        long available = 0;
        var zones = new List<ZoneDemand>();
        foreach (var zone in facts.Zones)
        {
            if (zone.ZoneId == Guid.Empty || zone.CityId == Guid.Empty || zone.ZoneVersion < 1 ||
                (cityId.HasValue && cityId != zone.CityId) || !seen.Add(zone.ZoneId) ||
                string.IsNullOrWhiteSpace(zone.ZoneName) || zone.ZoneName.Length > 200 ||
                zone.ZoneName.Any(char.IsControl) || zone.AvailableCaptains < 0 || zone.PendingTrips < 0)
                throw Conflict();
            available += zone.AvailableCaptains;
            zones.Add(new(zone.ZoneId, zone.ZoneName,
                levels.Classify(zone.AvailableCaptains, zone.PendingTrips),
                zone.AvailableCaptains, zone.PendingTrips, zone.Center is { } c ? new GeoPoint(c.Latitude, c.Longitude) : null));
        }

        // Every available captain belongs to exactly one disclosed zone. No
        // double counting or hidden mismatched totals may be presented.
        if (available != facts.Available) throw Conflict();
        if (!await authority.IsCurrentAsync(actor, operation, cityId, facts.Revision, ct) ||
            !Fresh(facts.ObservedAt)) throw Conflict();

        return (facts, zones.OrderBy(x => x.ZoneId).ToArray());
    }

    private bool Fresh(DateTimeOffset observed)
    {
        var now = clock.GetUtcNow();
        return observed <= now && now - observed <= policy.MaximumAge;
    }
    private static void RequireIdentity(AuthenticatedActor actor)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty) throw AppFault.Forbidden();
    }
    private static AppFault Conflict() => new(409, "state_conflict", "بيانات الطلب والأسطول غير مكتملة أو تغيرت");
}
