using Nuqla.Domain.Geography;

namespace Nuqla.Application.Trips;

public static class TripTransaction
{
    public static string LockKey(Guid tripId) =>
        tripId != Guid.Empty ? "trip:" + tripId : throw new ArgumentException("Trip ID required.", nameof(tripId));
}

public sealed record DispatchableTripFacts(Guid TripId, Guid RiderId, long Version, string Status,
    GeoCoordinate CanonicalPickup, Guid CategoryId, int Passengers, long CategoryVersion);

/// <summary>TRP/DSP contract ratified for implementation. Read real persisted trip
/// facts, not an offer reconstruction. Stage only under the caller's READ COMMITTED
/// transaction and trip lock, verify expected version and searching state again.
/// No independent commit, no provider I/O under locks. DSP independently verifies
/// offer identity/expiry, actor, fleet and original MAP estimate; any failure
/// rolls back all participants. No default implementation is registered.</summary>
public interface ITripDispatchParticipant
{
    Task<DispatchableTripFacts?> ReadDispatchableAsync(Guid tripId, CancellationToken ct);
    Task<long> StageAssignmentAsync(Guid tripId, long expectedTripVersion, Guid captainId,
        Guid offerId, DateTimeOffset assignedAt, CancellationToken ct);
}
