using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

/// <summary>Internal read port. Call only for independently eligible fleet candidates.
/// This is an estimate, not a reservation or authorization to assign a trip.</summary>
public interface IFleetGeography
{
    Task<PickupEstimate?> GetPickupEstimateAsync(Guid captainId, GeoCoordinate canonicalPickup, CancellationToken ct);
}

public sealed record PickupEstimate(Guid CaptainId, Guid ZoneId, long ZoneVersion,
    DateTimeOffset LocationRecordedAt, long LocationSequence, long DistanceMeters,
    int DurationSeconds, DateTimeOffset CalculatedAt)
{
    // In-process trusted evidence, not transport or a public GPS projection.
    internal PickupLocationEvidence? CommitEvidence { get; init; }
}
