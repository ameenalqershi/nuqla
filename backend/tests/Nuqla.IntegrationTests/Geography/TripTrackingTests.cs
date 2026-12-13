using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;
using Nuqla.Infrastructure.Geography;

namespace Nuqla.IntegrationTests.Geography;

public sealed class TripTrackingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
    private static readonly GeoCoordinate CaptainPoint = new(15.35, 44.2);
    private static readonly GeoCoordinate Target = new(15.4, 44.3);
    private static TripTrackingScope Scope() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 2, Now.AddSeconds(-10), true, Target);
    private static AuthenticatedActor Actor(Guid id, string role, params string[] permissions) => new(id, Guid.NewGuid(), role, permissions);
    private static LocationObservation Observation(int offset = -2, long sequence = 1) => new(CaptainPoint, Now.AddSeconds(offset), 10, sequence);
    private static TripTrackingService Service(Authority authority, Tracking tracking, Roads roads) =>
        new(authority, tracking, roads, new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2), 50), new Clock());

    [Fact]
    public async Task Authorized_participants_receive_current_location_and_remaining_road_geometry()
    {
        var scope = Scope();
        var auth = new Authority(scope);
        var row = new Tracking(scope.CaptainId, Observation());
        var roads = new Roads();
        var service = Service(auth, row, roads);
        var result = await service.GetLocationAsync(Actor(scope.RiderId, "rider"), scope.TripId, default);
        Assert.Equal(1, result.Sequence);
        Assert.Equal(new GeoPoint(15.35,44.2), result.Point);
        var route = await service.GetRouteAsync(Actor(scope.CaptainId, "captain"), scope.TripId, default);
        Assert.Equal(scope.TripId, route.TripId);
        Assert.Equal(scope.Version, route.Version);
        Assert.Equal(1234, route.RemainingDistanceMeters);
        Assert.Equal(321, route.RemainingSeconds);
        Assert.Equal(CaptainPoint, roads.Origin);
        Assert.Equal(Target, roads.Destination);
        Assert.Equal(4, auth.Reads);
        var wire = WireValidator.FromEmbeddedContract();
        _ = wire.Decode<TripRoute>(JsonSerializer.Serialize(route, ContractJson.CreateOptions()));
    }

    [Fact]
    public async Task Unrelated_actors_and_staff_without_permission_do_not_read_gps_or_call_provider()
    {
        var scope = Scope();
        var auth = new Authority(scope);
        var row = new Tracking(scope.CaptainId, Observation());
        var roads = new Roads();
        var service = Service(auth,row,roads);
        foreach (var actor in new[] {Actor(Guid.NewGuid(),"rider"), Actor(Guid.NewGuid(),"captain")})
            Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(() => service.GetLocationAsync(actor,scope.TripId,default))).Status);
        Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(() => service.GetRouteAsync(Actor(Guid.NewGuid(),"control","map-01.getTripLocation"),scope.TripId,default))).Status);
        auth.Current = null;
        Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(() => service.GetRouteAsync(Actor(Guid.NewGuid(),"control","map-01.getTripRoute"),scope.TripId,default))).Status);
        Assert.Equal(0,row.Reads);
        Assert.Equal(0,roads.Calls);
    }

    [Fact]
    public async Task Prior_assignment_stale_future_or_absent_location_is_never_disclosed()
    {
        var scope = Scope();
        var auth = new Authority(scope);
        var roads = new Roads();
        foreach (var value in new LocationObservation?[] {null,Observation(-11),Observation(-31),Observation(1)})
        {
            var service = Service(auth,new Tracking(scope.CaptainId,value),roads);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(() => service.GetLocationAsync(Actor(scope.RiderId,"rider"),scope.TripId,default))).Status);
        }
        auth.Current = scope with {TrackingAllowed = false};
        Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(() => Service(auth,new Tracking(scope.CaptainId,Observation()),roads)
            .GetLocationAsync(Actor(scope.RiderId,"rider"),scope.TripId,default))).Status);
        Assert.Equal(0,roads.Calls);
    }

    [Fact]
    public async Task Reassignment_or_revocation_during_route_computation_invalidates_result()
    {
        var scope = Scope();
        var auth = new Authority(scope);
        var row = new Tracking(scope.CaptainId,Observation());
        var roads = new Roads {OnCompute = () => auth.Current = scope with {CaptainId = Guid.NewGuid(),Version = 3}};
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(() => Service(auth,row,roads)
            .GetRouteAsync(Actor(scope.RiderId,"rider"),scope.TripId,default))).Status);
        auth.Current = scope;
        roads.OnCompute = () => auth.Current = null;
        Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(() => Service(auth,row,roads)
            .GetRouteAsync(Actor(scope.RiderId,"rider"),scope.TripId,default))).Status);
    }

    [Fact]
    public async Task Changed_GPS_during_computation_cannot_be_advertised_as_current()
    {
        var scope = Scope();
        var row = new Tracking(scope.CaptainId,Observation());
        var roads = new Roads {OnCompute = () => row.Current = Observation(-1,2)};
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(() => Service(new Authority(scope),row,roads)
            .GetRouteAsync(Actor(scope.RiderId,"rider"),scope.TripId,default))).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Gps_changed_during_final_authority_read_is_not_disclosed(bool route)
    {
        var scope=Scope();
        var row=new Tracking(scope.CaptainId,Observation());
        var authority=new Authority(scope){OnRead = n => {if(n==2) row.Current=Observation(-1,2);}};
        var service=Service(authority,row,new Roads());
        var actor=Actor(scope.RiderId,"rider");
        var fault=await Assert.ThrowsAsync<AppFault>(async () =>
        {
            if(route) await service.GetRouteAsync(actor,scope.TripId,default);
            else await service.GetLocationAsync(actor,scope.TripId,default);
        });
        Assert.Equal(409,fault.Status);
    }

    [Theory]
    [InlineData("old")]
    [InlineData("future")]
    [InlineData("identical")]
    [InlineData("invalid")]
    public async Task Invalid_or_noncurrent_geometry_from_any_adapter_fails_closed(string kind)
    {
        var scope=Scope();
        var roads=new Roads();
        roads.Geometry=kind switch
        {
            "old"=>roads.Geometry with{CalculatedAt=Now.AddSeconds(-1)},
            "future"=>roads.Geometry with{CalculatedAt=Now.AddSeconds(1)},
            "identical"=>roads.Geometry with{Points=[new(15.35,44.2),new(15.35,44.2)]},
            _=>roads.Geometry with{Points=[new(91,44.2),new(15.4,44.3)]}
        };
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>Service(new Authority(scope),
            new Tracking(scope.CaptainId,Observation()),roads)
            .GetRouteAsync(Actor(scope.RiderId,"rider"),scope.TripId,default))).Status);
    }

    [Fact]
    public async Task Google_geojson_geometry_uses_correct_coordinate_order()
    {
        using var http = new HttpClient(new Handler(async request =>
        {
            Assert.Equal("routes.distanceMeters,routes.duration,routes.polyline.geoJsonLinestring",
                Assert.Single(request.Headers.GetValues("X-Goog-FieldMask")));
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.Equal("GEO_JSON_LINESTRING",body.RootElement.GetProperty("polylineEncoding").GetString());
            return Response("""{"routes":[{"distanceMeters":1234,"duration":"320.5s","polyline":{"geoJsonLinestring":{"type":"LineString","coordinates":[[44.2,15.35],[44.3,15.4]]}}}]}""");
        }));
        var route = await new GoogleRoadRouteProvider(http,Config(),new Clock()).ComputeGeometryAsync(CaptainPoint,Target,default);
        Assert.Equal(new GeoPoint(15.35,44.2),route.Points[0]);
        Assert.Equal(new GeoPoint(15.4,44.3),route.Points[1]);
        Assert.Equal(321,route.DurationSeconds);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"type":"Point","coordinates":[44.2,15.35]}""")]
    [InlineData("""{"type":"LineString","coordinates":[[44.2,15.35]]}""")]
    [InlineData("""{"type":"LineString","coordinates":[[44.2,91],[44.3,15.4]]}""")]
    [InlineData("""{"type":"LineString","coordinates":[[44.2,15.35],[44.2,15.35]]}""")]
    [InlineData("""{"type":"LineString","coordinates":[[44.2,"15.35"],[44.3,15.4]]}""")]
    public async Task Invalid_provider_geometry_fails_closed(string line)
    {
        var body = "{\"routes\":[{\"distanceMeters\":1234,\"duration\":\"321s\",\"polyline\":{\"geoJsonLinestring\":" + line + "}}]}";
        using var http = new HttpClient(new Handler(_ => Task.FromResult(Response(body))));
        var fault = await Assert.ThrowsAsync<AppFault>(() =>
            new GoogleRoadRouteProvider(http,Config(),new Clock()).ComputeGeometryAsync(CaptainPoint,Target,default));
        Assert.Equal(503,fault.Status);
    }

    private static IConfiguration Config() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string,string?> {["Maps:GoogleApiKey"] = "test-only"}).Build();
    private static HttpResponseMessage Response(string body) => new(HttpStatusCode.OK) {Content = new StringContent(body)};
    private sealed class Handler(Func<HttpRequestMessage,Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) => respond(request);
    }
    private sealed class Clock : TimeProvider {public override DateTimeOffset GetUtcNow() => Now;}
    private sealed class Authority(TripTrackingScope scope) : ITripTrackingAuthority
    {
        public TripTrackingScope? Current {get;set;} = scope;
        public int Reads {get;private set;}
        public Action<int>? OnRead {get;set;}
        public Task<TripTrackingScope?> ResolveAsync(AuthenticatedActor actor,Guid tripId,string operation,CancellationToken ct)
        {Reads++;OnRead?.Invoke(Reads);return Task.FromResult(Current);}
    }
    private sealed class Tracking(Guid captainId,LocationObservation? value) : ITrackingRepository
    {
        public LocationObservation? Current {get;set;} = value;
        public int Reads {get;private set;}
        public Task<LocationObservation?> GetLatestAsync(Guid id,CancellationToken ct)
        {Reads++;return Task.FromResult(id == captainId ? Current : null);}
        public Task RequireWriteTransactionAsync(Guid captainId, CancellationToken ct) => Task.CompletedTask;
        public Task StoreLatestAsync(Guid id,LocationObservation observation,CancellationToken ct) => throw new NotSupportedException();
    }
    private sealed class Roads : IRoadGeometryProvider
    {
        public Action? OnCompute {get;set;}
        public GeoCoordinate Origin {get;private set;}
        public GeoCoordinate Destination {get;private set;}
        public int Calls {get;private set;}
        public RouteGeometry Geometry {get;set;} = new([new(15.35,44.2),new(15.4,44.3)],1234,321,Now);
        public Task<RouteGeometry> ComputeGeometryAsync(GeoCoordinate origin,GeoCoordinate destination,CancellationToken ct)
        {Origin=origin;Destination=destination;Calls++;OnCompute?.Invoke();return Task.FromResult(Geometry);}
    }
}
