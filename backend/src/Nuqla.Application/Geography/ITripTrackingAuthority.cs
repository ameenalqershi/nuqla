using Nuqla.Application.Identity;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

// Must be supplied by durable TRP-01 + ID-02. No in-memory production fallback.
// Return null when the trip is missing or actor's current session/resource scope
// is denied. Check account/session revocation as well as staff scope at every read.
public interface ITripTrackingAuthority
{
    Task<TripTrackingScope?> ResolveAsync(AuthenticatedActor actor, Guid tripId, string operation, CancellationToken ct);
}

// Every reassignment, phase change, or route target change must advance Version.
// Tracking starts at assignment; previously collected GPS cannot be exposed.
public sealed record TripTrackingScope(Guid TripId, Guid RiderId, Guid CaptainId,
    long Version, DateTimeOffset AssignedAt, bool TrackingAllowed,
    GeoCoordinate RemainingTarget);
