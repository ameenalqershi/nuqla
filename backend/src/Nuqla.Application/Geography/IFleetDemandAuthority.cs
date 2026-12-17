using Nuqla.Application.Identity;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

/// <summary>Durable, scope-filtered aggregate projection, not a GPS scan.
/// CAP/DSP/TRP must supply a consistent snapshot of actual approved duty and
/// pending dispatchable trips, each counted at most once. Available requires
/// fresh accepted GPS in one enabled zone; busy/offline are disjoint, breaks
/// are not available. Include every disclosable enabled zone, including known
/// zero counts. Apply city/resource scope and aggregate privacy policy before
/// returning any facts. Null means denied/missing; incomplete data is not zero.
/// No production default or cross-module table scan is registered by MAP.</summary>
public interface IFleetDemandAuthority
{
    Task<FleetDemandFacts?> ReadAsync(AuthenticatedActor actor, string operation,
        Guid? cityId, CancellationToken ct);
    /// <summary>Recheck live session, scope, privacy policy and snapshot revision
    /// before disclosure. The revision must cover the entire scoped snapshot.</summary>
    Task<bool> IsCurrentAsync(AuthenticatedActor actor, string operation, Guid? cityId,
        long revision, CancellationToken ct);
}

public sealed record ZoneDemandFacts(Guid ZoneId, Guid CityId, string ZoneName,
    long ZoneVersion, int AvailableCaptains, int PendingTrips, GeoCoordinate? Center = null);

public sealed record FleetDemandFacts(long Revision, DateTimeOffset ObservedAt,
    bool Complete, int Available, int Busy, int Offline,
    IReadOnlyList<ZoneDemandFacts> Zones);
