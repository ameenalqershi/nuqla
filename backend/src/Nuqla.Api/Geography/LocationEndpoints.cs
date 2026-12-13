using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Geography;
using Nuqla.Contracts.V1;
namespace Nuqla.Api.Geography;

public static class LocationEndpoints
{
    public static void MapLocations(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/locations/search", async (JsonElement body, string? cursor, int? limit, LocationService service, CancellationToken ct) =>
            Results.Ok(await service.SearchAsync(RequestContracts.Decode<PlaceQuery>(body), cursor, limit ?? 20, ct)))
            .ForOperation("searchLocations").RequireRateLimiting("maps");
        app.MapPost("/api/v1/locations/reverse", async (JsonElement body, LocationService service, CancellationToken ct) =>
            Results.Ok(await service.ReverseAsync(RequestContracts.Decode<GeoPoint>(body), ct)))
            .ForOperation("reverseGeocode").RequireRateLimiting("maps");
    }
}
