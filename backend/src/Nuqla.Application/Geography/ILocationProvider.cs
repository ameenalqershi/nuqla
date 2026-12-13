using Nuqla.Contracts.V1;
namespace Nuqla.Application.Geography;

public interface ILocationProvider
{
    Task<AddressPage> SearchAsync(PlaceQuery query, string? cursor, int limit, CancellationToken ct);
    Task<Address?> ReverseAsync(GeoPoint point, CancellationToken ct);
}
