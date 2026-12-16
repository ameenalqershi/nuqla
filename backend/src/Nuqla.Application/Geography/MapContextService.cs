using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public sealed class MapContextService(IZoneRepository zones, ICityGeographyAuthority cities)
{
    public async Task<MapContext> ResolveAsync(AuthenticatedActor actor, GeoPoint request, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty ||
            actor.Role is not ("rider" or "captain" or "control") ||
            (actor.Role == "control" && !actor.Permissions.Contains("map-01.getMapContext", StringComparer.Ordinal)))
            throw AppFault.Forbidden();

        GeoCoordinate point;
        try
        {
            if (request is null) throw new ArgumentException();
            point = new(request.Latitude, request.Longitude);
        }
        catch (ArgumentException) { throw AppFault.Invalid("إحداثيات الموقع غير صحيحة"); }

        var zone = (await ServiceZoneResolver.FindUniqueAsync(zones, [point], ct))[0]
            ?? throw AppFault.Missing();
        var city = await cities.ResolveAsync(actor, zone.CityId, point, ct)
            ?? throw AppFault.Missing();
        if (city.CityId != zone.CityId || city.Point != point || city.CountryCode != "YE" ||
            city.Version < 1 || !ValidText(city.CityName) ||
            (city.StreetName is not null && !ValidText(city.StreetName)) ||
            (city.DistrictName is not null && !ValidText(city.DistrictName)))
            throw new AppFault(409, "state_conflict", "تعذر التحقق من بيانات المدينة");

        // An external lookup can take time. Never return a context for a zone
        // which changed city, version or membership while that lookup ran.
        var current = (await ServiceZoneResolver.FindUniqueAsync(zones, [point], ct))[0];
        if (!ServiceZoneResolver.SameEvidence(zone, current))
            throw new AppFault(409, "state_conflict", "تغيرت منطقة الخدمة؛ أعد المحاولة");

        // A city/session scope may be revoked during the catalog scan. Recheck
        // the exact authoritative facts, then reject zone changes during that
        // recheck too. No cross-source atomic snapshot is implied.
        var confirmed = await cities.ResolveAsync(actor, zone.CityId, point, ct)
            ?? throw AppFault.Missing();
        if (confirmed != city)
            throw new AppFault(409, "state_conflict", "تغيرت بيانات المدينة؛ أعد المحاولة");
        var finalZone = (await ServiceZoneResolver.FindUniqueAsync(zones, [point], ct))[0];
        if (!ServiceZoneResolver.SameEvidence(zone, finalZone))
            throw new AppFault(409, "state_conflict", "تغيرت منطقة الخدمة؛ أعد المحاولة");

        return new(city.CityId, city.CityName, new GeoPoint(point.Latitude, point.Longitude),
            city.StreetName, city.DistrictName);
    }

    private static bool ValidText(string? text) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= 200 && !text.Any(char.IsControl);
}
