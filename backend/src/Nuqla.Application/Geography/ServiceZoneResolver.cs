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
            foreach (var zone in page)
            {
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
        throw new AppFault(503, "maps_unavailable", "تعذر التحقق من جميع مناطق الخدمة");
    }
}
