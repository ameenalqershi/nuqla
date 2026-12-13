using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
namespace Nuqla.Application.Geography;

public sealed class LocationService(ILocationProvider provider)
{
    public Task<AddressPage> SearchAsync(PlaceQuery request, string? cursor, int limit, CancellationToken ct)
    {
        if (request.Query.Trim().Length is < 2 or > 200 || limit is < 1 or > 100 || cursor?.Length > 2048)
            throw AppFault.Invalid("أدخل اسم المكان من حرفين إلى 200 حرف");
        if (request.Near is not null) Validate(request.Near);
        return provider.SearchAsync(request with { Query = request.Query.Trim() }, cursor, limit, ct);
    }
    public async Task<Address> ReverseAsync(GeoPoint point, CancellationToken ct)
    {
        Validate(point);
        return await provider.ReverseAsync(point, ct) ?? throw AppFault.Missing();
    }
    private static void Validate(GeoPoint point)
    {
        if (!double.IsFinite(point.Latitude) || !double.IsFinite(point.Longitude) ||
            point.Latitude is < -90 or > 90 || point.Longitude is < -180 or > 180)
            throw AppFault.Invalid("إحداثيات الموقع غير صحيحة");
    }
}
