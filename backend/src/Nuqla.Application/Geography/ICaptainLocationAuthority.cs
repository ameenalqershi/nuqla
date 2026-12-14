using Nuqla.Application.Identity;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

/// <summary>CAP-02 and ID-02 must provide this authority from current durable facts.
/// List only approved, currently trackable captains within the actor's live
/// session and resource scope, in strict ascending captain-ID order. Apply scope
/// BEFORE pagination; never provide a global GPS scan. Recheck actual point/city
/// scope, approval and tracking consent after reading the observation. Null means
/// denied or missing. Any duty/scope/assignment change must change the revision.
/// No production implementation or policy defaults are registered by MAP-01.</summary>
public interface ICaptainLocationAuthority
{
    Task<IReadOnlyList<CaptainLocationScope>> ListAsync(AuthenticatedActor actor,
        Guid? after, int take, CancellationToken ct);
    Task<CaptainLocationScope?> ResolveAsync(AuthenticatedActor actor,
        Guid captainId, GeoCoordinate observedPoint, CancellationToken ct);
}

public sealed record CaptainLocationScope(Guid CaptainId, long DutyVersion,
    long ScopeVersion, DateTimeOffset TrackingSince, string Availability);
