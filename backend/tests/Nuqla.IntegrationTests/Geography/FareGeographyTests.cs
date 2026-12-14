using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;
using Nuqla.Infrastructure.Geography;

namespace Nuqla.IntegrationTests.Geography;

public sealed class FareGeographyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
    private static Address At(double lat, double lon) => new(Guid.NewGuid(), "Provider name", "Yemen", new(lat, lon));
    private static ServiceZone Zone(bool enabled = true) => new(Guid.NewGuid(), Guid.NewGuid(), "Test",
        [new(15,44), new(15,45), new(16,45), new(16,44)], enabled, 10000, 3);

    [Fact]
    public async Task Pricing_receives_only_canonical_addresses_zone_versions_and_road_metrics()
    {
        var pickup = At(15.35, 44.2);
        var to = At(15.4, 44.3);
        var zone = Zone();
        var location = new Locations(pickup, to);
        var route = new Roads();
        var service = new FareGeographyService(location, new Zones(zone), route);
        var result = await service.ResolveAsync(pickup with {Label = "untrusted", Point = new(15.35001, 44.2)}, to, default);
        Assert.Equal(pickup, result.Pickup);
        Assert.Equal(to, result.Destination);
        Assert.Equal(zone.Id, result.PickupZoneId);
        Assert.Equal(zone.Id, result.DestinationZoneId);
        Assert.Equal(3, result.PickupZoneVersion);
        Assert.Equal(3, result.DestinationZoneVersion);
        Assert.Equal(10000, result.PickupZoneMultiplierBasisPoints);
        Assert.Equal(10000, result.DestinationZoneMultiplierBasisPoints);
        Assert.Equal(17_500, result.DistanceMeters);
        Assert.Equal(1_250, result.DurationSeconds);
        Assert.Equal(Now, result.CalculatedAt);
        Assert.Equal(new GeoCoordinate(pickup.Point.Latitude, pickup.Point.Longitude), route.Origin);
    }

    [Fact]
    public async Task Unknown_or_shifted_address_and_outside_or_overlapping_zones_fail_closed()
    {
        var pickup = At(15.35, 44.2);
        var to = At(15.4, 44.3);
        var route = new Roads();
        var service = new FareGeographyService(new Locations(pickup, to), new Zones(Zone()), route);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => service.ResolveAsync(pickup with {Id = Guid.NewGuid()}, to, default))).Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => service.ResolveAsync(pickup with {Point = new(15.36,44.2)}, to, default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => service.ResolveAsync(pickup, pickup, default))).Status);
        var outside = At(16.1, 44.3);
        var outsideService = new FareGeographyService(new Locations(pickup, outside), new Zones(Zone()), route);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => outsideService.ResolveAsync(pickup, outside, default))).Status);
        var disabledService = new FareGeographyService(new Locations(pickup, to), new Zones(Zone(false)), route);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => disabledService.ResolveAsync(pickup, to, default))).Status);
        var ambiguousService = new FareGeographyService(new Locations(pickup, to), new Zones(Zone(), Zone()), route);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => ambiguousService.ResolveAsync(pickup, to, default))).Status);
        Assert.Equal(0, route.Calls);
    }

    [Fact]
    public async Task Poi_not_returned_by_reverse_lookup_must_match_search_id_and_location()
    {
        var pickup = At(15.35, 44.2);
        var to = At(15.4, 44.3);
        var locations = new Locations(pickup, to) { ReverseReturnsNull = true };
        var service = new FareGeographyService(locations, new Zones(Zone()), new Roads());
        var result = await service.ResolveAsync(pickup, to, default);
        Assert.Equal(pickup.Id, result.Pickup.Id);
        Assert.Equal(2, locations.SearchCalls);
    }

    [Fact]
    public async Task Missing_road_route_does_not_fall_back_to_straight_line()
    {
        var pickup = At(15.35, 44.2);
        var to = At(15.4, 44.3);
        var service = new FareGeographyService(new Locations(pickup, to), new Zones(Zone()),
            new Roads { Metrics = new(0, 0, Now) });
        Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() => service.ResolveAsync(pickup, to, default))).Status);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("disabled")]
    [InlineData("overlap")]
    [InlineData("removed")]
    [InlineData("same-version-multiplier")]
    public async Task Zone_changes_during_provider_io_invalidate_quote_evidence(string change)
    {
        var pickup = At(15.35,44.2);
        var destination = At(15.4,44.3);
        var zone = Zone();
        var zones = new Zones(zone);
        var roads = new Roads { OnCompute = () => zones.Items = change switch
        {
            "version" => [zone.Revise(zone.CityId,zone.Name,zone.Polygon,true,12000)],
            "disabled" => [zone.Revise(zone.CityId,zone.Name,zone.Polygon,false,10000)],
            "overlap" => [zone,Zone()],
            "removed" => [],
            _ => [new ServiceZone(zone.Id,zone.CityId,zone.Name,zone.Polygon,true,12000,zone.Version)]
        }};
        var service = new FareGeographyService(new Locations(pickup,destination),zones,roads);
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(() => service.ResolveAsync(pickup,destination,default))).Status);
        Assert.Equal(1,roads.Calls);
    }

    [Fact]
    public async Task Duplicate_unrelated_zone_rows_are_not_a_complete_catalog()
    {
        var pickup = At(15.35,44.2);
        var destination = At(15.4,44.3);
        var zone = Zone();
        var unrelated = new ServiceZone(Guid.NewGuid(),Guid.NewGuid(),"Unrelated",
            [new(10,40),new(10,41),new(11,41),new(11,40)],true,10000);
        var roads = new Roads();
        var service = new FareGeographyService(new Locations(pickup,destination),
            new Zones(zone,unrelated,unrelated),roads);
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(() => service.ResolveAsync(pickup,destination,default))).Status);
        Assert.Equal(0,roads.Calls);
    }

    [Fact]
    public async Task Google_routes_request_and_fractional_duration_are_handled()
    {
        using var http = new HttpClient(new Handler(async request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://routes.googleapis.com/directions/v2:computeRoutes", request.RequestUri!.AbsoluteUri);
            Assert.Equal("test-only", Assert.Single(request.Headers.GetValues("X-Goog-Api-Key")));
            Assert.Equal("routes.distanceMeters,routes.duration", Assert.Single(request.Headers.GetValues("X-Goog-FieldMask")));
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.Equal("DRIVE", body.RootElement.GetProperty("travelMode").GetString());
            Assert.Equal(15.35, body.RootElement.GetProperty("origin").GetProperty("location").GetProperty("latLng").GetProperty("latitude").GetDouble());
            return Response("""{"routes":[{"distanceMeters":17500,"duration":"1249.250s"}]}""");
        }));
        var provider = new GoogleRoadRouteProvider(http, Config("test-only"), new Clock());
        var result = await provider.ComputeAsync(new(15.35,44.2), new(15.4,44.3), default);
        Assert.Equal(new RoadRouteMetrics(17500,1250,Now), result);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"routes\":[]}")]
    [InlineData("{\"routes\":[{\"distanceMeters\":0,\"duration\":\"5s\"}]}")]
    [InlineData("{\"routes\":[{\"distanceMeters\":100,\"duration\":\"-5s\"}]}")]
    [InlineData("{\"routes\":[{\"distanceMeters\":100,\"duration\":\"x\"}]}")]
    [InlineData("{\"routes\":[{\"distanceMeters\":100,\"duration\":5}]}")]
    [InlineData("{\"routes\":[{\"distanceMeters\":100,\"duration\":\"2147483648s\"}]}")]
    [InlineData("{\"routes\":[null]}")]
    [InlineData("not-json")]
    public async Task Malformed_or_absent_google_routes_fail_closed(string body)
    {
        using var http = new HttpClient(new Handler(_ => Task.FromResult(Response(body))));
        var provider = new GoogleRoadRouteProvider(http, Config("test-only"), new Clock());
        var failure = await Assert.ThrowsAsync<AppFault>(() => provider.ComputeAsync(new(15.35,44.2),new(15.4,44.3),default));
        Assert.Equal(503, failure.Status);
        Assert.Equal("maps_unavailable", failure.Code);
    }

    [Fact]
    public async Task Missing_credentials_and_http_errors_fail_closed()
    {
        using var http = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden))));
        foreach (var key in new string?[] {null, "test-only"})
        {
            var provider = new GoogleRoadRouteProvider(http, Config(key), new Clock());
            Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() => provider.ComputeAsync(new(15,44),new(16,45),default))).Status);
        }
    }

    private static IConfiguration Config(string? key) => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string,string?> {["Maps:GoogleApiKey"] = key}).Build();
    private static HttpResponseMessage Response(string body) => new(HttpStatusCode.OK) {Content = new StringContent(body)};
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => respond(request);
    }
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class Locations(params Address[] addresses) : ILocationProvider
    {
        public bool ReverseReturnsNull { get; init; }
        public int SearchCalls { get; private set; }
        public Task<Address?> ReverseAsync(GeoPoint point, CancellationToken ct) => Task.FromResult(
            ReverseReturnsNull ? null : addresses.MinBy(a => new GeoCoordinate(a.Point.Latitude,a.Point.Longitude)
                .DistanceMetersTo(new(point.Latitude, point.Longitude))));
        public Task<AddressPage> SearchAsync(PlaceQuery query, string? cursor, int limit, CancellationToken ct)
        { SearchCalls++; return Task.FromResult(new AddressPage(addresses, null)); }
    }
    private sealed class Roads : IRoadRouteProvider
    {
        public RoadRouteMetrics Metrics { get; init; } = new(17_500, 1_250, Now);
        public GeoCoordinate Origin { get; private set; }
        public int Calls { get; private set; }
        public Action? OnCompute { get; init; }
        public Task<RoadRouteMetrics> ComputeAsync(GeoCoordinate origin, GeoCoordinate destination, CancellationToken ct)
        { Origin = origin; Calls++; OnCompute?.Invoke(); return Task.FromResult(Metrics); }
    }
    private sealed class Zones(params ServiceZone[] zones) : IZoneRepository
    {
        public ServiceZone[] Items { get; set; } = zones;
        public Task<IReadOnlyList<ServiceZone>> ListAsync(Guid? cityId, Guid? after, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ServiceZone>>(Items.Where(z => !after.HasValue || z.Id.CompareTo(after.Value) > 0).OrderBy(z => z.Id).Take(take).ToArray());
        public Task<ServiceZone?> GetAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public void Add(ServiceZone zone) => throw new NotSupportedException();
        public void Replace(ServiceZone zone) => throw new NotSupportedException();
    }
}
