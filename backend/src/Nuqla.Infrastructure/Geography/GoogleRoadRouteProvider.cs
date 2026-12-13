using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Domain.Geography;
using Nuqla.Contracts.V1;

namespace Nuqla.Infrastructure.Geography;

/// <summary>Google Routes API v2. No synthetic or straight-line fallback for fares.</summary>
public sealed class GoogleRoadRouteProvider(HttpClient http, IConfiguration config, TimeProvider clock)
    : IRoadRouteProvider, IRoadGeometryProvider
{
    public async Task<RoadRouteMetrics> ComputeAsync(GeoCoordinate origin, GeoCoordinate destination, CancellationToken ct)
    {
        var result = await ComputeCoreAsync(origin, destination, false, ct);
        return new(result.DistanceMeters, result.DurationSeconds, result.CalculatedAt);
    }

    public Task<RouteGeometry> ComputeGeometryAsync(GeoCoordinate origin, GeoCoordinate destination, CancellationToken ct) =>
        ComputeCoreAsync(origin, destination, true, ct);

    private async Task<RouteGeometry> ComputeCoreAsync(GeoCoordinate origin, GeoCoordinate destination,
        bool includeGeometry, CancellationToken ct)
    {
        var key = config["Maps:GoogleApiKey"];
        if (string.IsNullOrWhiteSpace(key)) throw Unavailable();
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://routes.googleapis.com/directions/v2:computeRoutes")
        {
            Content = JsonContent.Create(new
            {
                origin = Waypoint(origin),
                destination = Waypoint(destination),
                travelMode = "DRIVE",
                routingPreference = "TRAFFIC_UNAWARE",
                computeAlternativeRoutes = false,
                polylineEncoding = "GEO_JSON_LINESTRING"
            })
        };
        request.Headers.Add("X-Goog-Api-Key", key);
        request.Headers.Add("X-Goog-FieldMask", includeGeometry
            ? "routes.distanceMeters,routes.duration,routes.polyline.geoJsonLinestring"
            : "routes.distanceMeters,routes.duration");
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw Unavailable();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!document.RootElement.TryGetProperty("routes", out var routes) ||
                routes.ValueKind != JsonValueKind.Array || routes.GetArrayLength() != 1)
                throw Unavailable();
            var route = routes[0];
            if (!route.TryGetProperty("distanceMeters", out var distanceValue) ||
                distanceValue.ValueKind != JsonValueKind.Number ||
                !distanceValue.TryGetInt64(out var distance) || distance <= 0 ||
                !route.TryGetProperty("duration", out var durationValue) ||
                durationValue.ValueKind != JsonValueKind.String)
                throw Unavailable();
            var duration = durationValue.GetString();
            if (duration is null || !duration.EndsWith('s') ||
                !decimal.TryParse(duration.AsSpan(0, duration.Length - 1), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var seconds) ||
                seconds <= 0 || seconds > int.MaxValue)
                throw Unavailable();
            var points = includeGeometry ? ReadGeometry(route) : Array.Empty<GeoPoint>();
            return new(points, distance, checked((int)Math.Ceiling(seconds)), clock.GetUtcNow());
        }
        catch (HttpRequestException) { throw Unavailable(); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw Unavailable(); }
        catch (JsonException) { throw Unavailable(); }
        catch (InvalidOperationException) { throw Unavailable(); }
        catch (ArgumentException) { throw Unavailable(); }
    }

    private static GeoPoint[] ReadGeometry(JsonElement route)
    {
        if (!route.TryGetProperty("polyline", out var polyline) ||
            !polyline.TryGetProperty("geoJsonLinestring", out var line) ||
            !line.TryGetProperty("type", out var type) || type.GetString() != "LineString" ||
            !line.TryGetProperty("coordinates", out var coordinates) ||
            coordinates.ValueKind != JsonValueKind.Array ||
            coordinates.GetArrayLength() is < 2 or > 10000)
            throw Unavailable();
        var points = new List<GeoPoint>(coordinates.GetArrayLength());
        foreach (var pair in coordinates.EnumerateArray())
        {
            if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2 ||
                pair[0].ValueKind != JsonValueKind.Number || pair[1].ValueKind != JsonValueKind.Number)
                throw Unavailable();
            // GeoJSON order is longitude then latitude; NUQLA contract is latitude then longitude.
            var point = new GeoCoordinate(pair[1].GetDouble(), pair[0].GetDouble());
            points.Add(new(point.Latitude, point.Longitude));
        }
        if (points.All(p => p == points[0])) throw Unavailable();
        return points.ToArray();
    }

    private static object Waypoint(GeoCoordinate p) =>
        new { location = new { latLng = new { latitude = p.Latitude, longitude = p.Longitude } } };

    private static AppFault Unavailable() => new(503, "maps_unavailable", "خدمة تحديد المسار غير متاحة");
}
