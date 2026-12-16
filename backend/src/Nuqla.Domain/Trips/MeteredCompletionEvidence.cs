namespace Nuqla.Domain.Trips;

/// <summary>Trusted persisted measurement and explicit approved metered policy.
/// Excludes coupons, waiting charges and other adjustments. Not a client DTO.</summary>
public sealed record MeteredCompletionEvidence(Guid TripId, long TripVersion,
    Guid EvidenceId, Guid PolicyId, long DistanceMeters, int DurationSeconds,
    bool PeakApplies, DateTimeOffset MeasuredThrough);
