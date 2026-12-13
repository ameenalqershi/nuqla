using Nuqla.Application.Identity;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

/// <summary>Approved city catalog + verified geographic facts. The implementation
/// must verify the current account/session, staff city scope, enabled city,
/// country and requested point using authoritative data. Return null if denied or
/// missing. Optional street/district must be verified, not guessed from a label.
/// Never derive a city identifier from a zone name or an external place ID.
/// No production default is registered.</summary>
public interface ICityGeographyAuthority
{
    Task<CityGeographyFacts?> ResolveAsync(AuthenticatedActor actor, Guid cityId,
        GeoCoordinate point, CancellationToken ct);
}

public sealed record CityGeographyFacts(Guid CityId, string CityName, string CountryCode,
    GeoCoordinate Point, long Version, string? StreetName = null, string? DistrictName = null);
