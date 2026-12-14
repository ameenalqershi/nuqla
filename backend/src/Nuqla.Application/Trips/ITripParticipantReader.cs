using Nuqla.Application.Identity;
using Nuqla.Domain.Trips;

namespace Nuqla.Application.Trips;

/// <summary>Current persisted participant facts only; not permission to link a
/// ticket or disclose GPS. The consuming module owns operation policy, historical
/// participant eligibility and consent. No arbitrary staff access.</summary>
public sealed record TripParticipantFacts(Guid TripId, Guid RiderId, Guid? CaptainId,
    TripLifecycleStatus Status, long Version, DateTimeOffset? AssignedAt);

public interface ITripParticipantReader
{
    Task<TripParticipantFacts?> ReadAsync(AuthenticatedActor actor, Guid tripId, CancellationToken ct);

    /// <summary>Caller holds the exact trip lock after the command idempotency
    /// lock and before support-owner/attachment locks. Retain through commit.
    /// Does not acquire locks or commit independently.</summary>
    Task<TripParticipantFacts?> ReadUnderTripLockAsync(AuthenticatedActor actor, Guid tripId, CancellationToken ct);
}
