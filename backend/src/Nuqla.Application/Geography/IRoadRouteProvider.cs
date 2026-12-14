using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public interface IRoadRouteProvider
{
    Task<RoadRouteMetrics> ComputeAsync(GeoCoordinate origin, GeoCoordinate destination, CancellationToken ct);
}

public sealed record RoadRouteMetrics(long DistanceMeters, int DurationSeconds, DateTimeOffset CalculatedAt);
