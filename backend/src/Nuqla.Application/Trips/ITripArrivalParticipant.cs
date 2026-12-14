using Nuqla.Application.Identity;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Trips;

namespace Nuqla.Application.Trips;

public sealed record TripArrivalFacts(Guid TripId, Guid RiderId, Guid CaptainId,
    long TripVersion, Guid VehicleId, long DutyVersion, GeoCoordinate CanonicalPickup,
    DateTimeOffset AssignedAt);

/// <summary>Required server authority for the approved arrival policy.
/// Verify the exact assignment and any required accepted location evidence
/// in the caller transaction, after fleet, using geography then captain
/// location locks if needed. No network I/O, nested commit or default grant.
/// A missing policy or evidence must fail closed.</summary>
public interface ITripArrivalAuthority
{
    Task<bool> CanArriveAsync(AuthenticatedActor actor, TripArrivalFacts facts, CancellationToken ct);
}

/// <summary>Internal captain arrival transition, not a public endpoint.
/// Caller holds idempotency and trip resource lock and owns commit/rollback.</summary>
public interface ITripArrivalParticipant
{
    Task<TripParticipantFacts> StageArrivedAsync(AuthenticatedActor actor, Guid tripId,
        long expectedVersion, ITripArrivalAuthority authority, CancellationToken ct);
}
