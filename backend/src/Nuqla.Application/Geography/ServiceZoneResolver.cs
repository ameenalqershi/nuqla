using Nuqla.Application.Common;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

internal static class ServiceZoneResolver
{
    private const int PageSize = 100;
    private const int MaxPages = 100;

    internal static async Task<ServiceZone?[]> FindUniqueAsync(IZoneRepository zones,
        GeoCoordinate[] points, CancellationToken ct)
    {
        var matches = new ServiceZone?[points.Length];
        Guid? cursor = null;
        for (var pageNumber = 0; pageNumber < MaxPages; pageNumber++)
        {
            var page = await zones.ListAsync(null, cursor, PageSize, ct);
            if (page.Count > PageSize)
                throw Incomplete();
            var previous = cursor;
            foreach (var zone in page)
            {
                // A broken keyset provider must not silently omit or repeat
                // rows, even if those rows do not contain a requested point.
                if (previous is { } last && zone.Id.CompareTo(last) <= 0)
                    throw Incomplete();
                previous = zone.Id;
                for (var i = 0; i < points.Length; i++)
                {
                    if (!zone.Contains(points[i])) continue;
                    if (matches[i] is not null)
                        throw new AppFault(409, "state_conflict", "تداخل مناطق الخدمة؛ تعذر تحديد المنطقة");
                    matches[i] = zone;
                }
            }
            if (page.Count < PageSize) return matches;
            var next = page[^1].Id;
            if (next == cursor) break;
            cursor = next;
        }
        throw Incomplete();
    }

    internal static bool SameEvidence(ServiceZone? before, ServiceZone? after) =>
        before is not null && after is not null && before.Enabled && after.Enabled &&
        before.Id == after.Id && before.CityId == after.CityId &&
        before.Version == after.Version &&
        before.PriceMultiplierBasisPoints == after.PriceMultiplierBasisPoints &&
        before.Polygon.SequenceEqual(after.Polygon);

    private static AppFault Incomplete() =>
        new(503, "maps_unavailable", "تعذر التحقق من جميع مناطق الخدمة");
}
