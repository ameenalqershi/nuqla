using Nuqla.Application.Identity;

namespace Nuqla.Application.Geography;

/// <summary>Reports-only scoped aggregate projection. An explicitly resolved city
/// is mandatory; optional zone IDs mean the exact selected authorized zones,
/// not additional permissions. Null means missing/denied/unavailable, not zero.
/// Durable CAP/DSP/TRP facts and ID-02 resource policy are required. No raw
/// coordinates, rider/captain identifiers, historical forecast samples or
/// unapproved commercial assumptions. Count each eligible entity at most once.
/// Return all authorized enabled zones for a null selection, including known zeros.</summary>
public interface IFleetReportingAggregateAuthority
{
    Task<FleetReportingAggregate?> ReadAsync(AuthenticatedActor actor,
        FleetReportingSelection selection,CancellationToken ct);

    /// <summary>Revalidate the exact operation, city, zone selection, live session,
    /// report scope, privacy policy and entire aggregate revision. A revision
    /// must change whenever relevant facts or their authorization change.</summary>
    Task<bool> IsCurrentAsync(AuthenticatedActor actor,FleetReportingSelection selection,
        long revision,CancellationToken ct);
}

public sealed record FleetReportingSelection(string Operation,Guid CityId,
    IReadOnlyList<Guid>? ZoneIds);
public sealed record FleetReportingAggregate(Guid CityId,long Revision,DateTimeOffset ObservedAt,
    bool Complete,int AvailableCaptains,int PendingTrips,IReadOnlyList<ZoneDemandFacts> Zones)
{
    // In-process evidence only, never part of the public wire or authority input.
    internal FleetReportingReadStamp? ReadStamp { get; init; }
}

internal sealed record FleetReportingReadStamp(Guid ActorId,Guid SessionId,
    FleetReportingSelection Selection,FleetReportingAggregate Original);
