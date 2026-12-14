using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public interface IRoadGeometryProvider
{
    Task<RouteGeometry> ComputeGeometryAsync(GeoCoordinate origin, GeoCoordinate destination, CancellationToken ct);
}
