using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nuqla.Api.Composition;
using Nuqla.Api.Geography;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Persistence.Configurations;
using Npgsql;

namespace Nuqla.IntegrationTests.Geography;

// Exercises actual HTTP routing, session authentication and persisted GPS/zone
// rows. Authority ports are deliberately controlled until CAP/TRP/ID-02 and
// approved city/aggregate providers are supplied. No production activation.
public sealed class GeographyReadHttpTests
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();
    public sealed class GeographyReadModel(ModelCustomizerDependencies dependencies)
        : RelationalModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder model, DbContext context)
        {
            base.Customize(model, context);
            if (model.Model.FindEntityType("Nuqla.Infrastructure.Geography.CaptainLocationRow") is null)
                GeographyConfiguration.Apply(model);
        }
    }

    [PostgresFact]
    public async Task Real_read_routes_enforce_session_scope_contract_and_private_cache()
    {
        var source = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(source));
        var cs = new NpgsqlConnectionStringBuilder(source);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_geo_read_" + Guid.NewGuid().ToString("N") + "_test";
        void Configure(DbContextOptionsBuilder options)
        {
            NuqlaDbContext.Configure(options, cs.ConnectionString);
            options.ReplaceService<IModelCustomizer, GeographyReadModel>();
        }
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        Configure(options);
        await using var setup = new NuqlaDbContext(options.Options);
        var created = false;
        try
        {
            created = await setup.Database.EnsureCreatedAsync();
            Assert.True(created);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Nuqla"] = cs.ConnectionString;
            builder.AddNuqla();
            builder.Services.AddDbContext<NuqlaDbContext>(Configure);
            builder.Services.AddGeographyTracking(new LocationAcceptancePolicy(TimeSpan.FromMinutes(2),TimeSpan.Zero,100));
            builder.Services.AddTripTracking<TripAuthority>();
            builder.Services.AddMapContext<CityAuthority>();
            builder.Services.AddCaptainLocationReads<CaptainAuthority>();
            builder.Services.AddFleetDemandReads<DemandAuthority>(
                new FleetDemandReadPolicy(TimeSpan.FromMinutes(2),5000,15000,10));
            var state = new Facts();
            builder.Services.AddSingleton(state);
            builder.Services.RemoveAll<IRoadGeometryProvider>();
            builder.Services.AddScoped<IRoadGeometryProvider, RoadProvider>();
            await using var app = builder.Build();
            app.UseExceptionHandler();
            app.UseRouting();
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();
            app.MapGeographyTracking();
            app.MapTripTracking();
            app.MapGeographyContext();
            app.MapCaptainLocationReads();
            app.MapFleetDemandReads();
            await app.StartAsync();

            var rider = await Seed(app,"rider");
            var stranger = await Seed(app,"rider");
            var captain = await Seed(app,"captain");
            var otherCaptain = await Seed(app,"captain");
            var staff = await Seed(app,"control","map-01.getTripLocation","map-01.getTripRoute",
                "map-01.getMapContext","map-01.listCaptainLocations","map-01.getFleetSnapshot","map-01.createZone");
            var limited = await Seed(app,"control");
            state.Rider = rider.ActorId;
            state.Captain = captain.ActorId;
            state.Staff = staff.ActorId;
            state.Started = DateTimeOffset.UtcNow.AddSeconds(-5);
            using var client = app.GetTestClient();

            var point = new GeoPoint(15.35,44.2);
            var location = new LocationUpdate(point,DateTimeOffset.UtcNow,10,1);
            await Expect(client,HttpMethod.Post,"/api/v1/captains/me/location",captain.AccessToken,HttpStatusCode.NoContent,location);
            await Expect(client,HttpMethod.Post,"/api/v1/captains/me/location",otherCaptain.AccessToken,HttpStatusCode.NoContent,location);
            var zoneInput = new ZoneInput("Approved test zone",[new(15,44),new(15,45),new(16,45),new(16,44)],true,state.City,10000);
            using (var request = new HttpRequestMessage(HttpMethod.Post,"/api/v1/zones"))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",staff.AccessToken);
                request.Headers.Add("Idempotency-Key",Guid.NewGuid().ToString("N"));
                request.Content = JsonContent.Create(zoneInput);
                using var response = await client.SendAsync(request);
                response.EnsureSuccessStatusCode();
                state.Zone = Wire.Decode<Zone>(await response.Content.ReadAsStringAsync()).Id;
            }

            var trip = "/api/v1/trips/" + state.Trip;
            await Expect(client,HttpMethod.Get,trip+"/location",null,HttpStatusCode.Unauthorized);
            await Expect(client,HttpMethod.Get,trip+"/location",stranger.AccessToken,HttpStatusCode.NotFound);
            await Expect(client,HttpMethod.Get,trip+"/route",limited.AccessToken,HttpStatusCode.Forbidden);
            var accepted = await Read<LocationUpdate>(client,HttpMethod.Get,trip+"/location",rider.AccessToken);
            Assert.Equal(point,accepted.Point);
            Assert.Equal(1,accepted.Sequence);
            var route = await Read<TripRoute>(client,HttpMethod.Get,trip+"/route",captain.AccessToken);
            Assert.Equal(state.Trip,route.TripId);
            Assert.Equal(1500,route.RemainingDistanceMeters);
            state.RevokeTrip = true;
            await Expect(client,HttpMethod.Get,trip+"/location",rider.AccessToken,HttpStatusCode.NotFound);
            state.RevokeTrip = false;

            const string context = "/api/v1/locations/context";
            await Expect(client,HttpMethod.Post,context,limited.AccessToken,HttpStatusCode.Forbidden,point);
            await Expect(client,HttpMethod.Post,context,rider.AccessToken,HttpStatusCode.BadRequest,new{latitude=15,longitude=44,unexpected=true});
            await Expect(client,HttpMethod.Post,context,rider.AccessToken,HttpStatusCode.NotFound,new GeoPoint(10,10));
            var map = await Read<MapContext>(client,HttpMethod.Post,context,rider.AccessToken,point);
            Assert.Equal(state.City,map.CityId);
            Assert.Equal(point,map.Point);

            const string locations = "/api/v1/captains/locations";
            await Expect(client,HttpMethod.Get,locations,captain.AccessToken,HttpStatusCode.Forbidden);
            await Expect(client,HttpMethod.Get,locations,limited.AccessToken,HttpStatusCode.Forbidden);
            await Expect(client,HttpMethod.Get,locations+"?cursor=invalid",staff.AccessToken,HttpStatusCode.BadRequest);
            var list = await Read<CaptainLocationPage>(client,HttpMethod.Get,locations,staff.AccessToken);
            var item = Assert.Single(list.Items);
            Assert.Equal(captain.ActorId,item.CaptainId);
            Assert.Equal("online",item.Availability);
            state.RevokeCaptain = true;
            await Expect(client,HttpMethod.Get,locations,staff.AccessToken,HttpStatusCode.Conflict);
            state.RevokeCaptain = false;

            const string fleet = "/api/v1/fleet/snapshot";
            var demand = "/api/v1/demand-map?cityId="+state.City;
            await Expect(client,HttpMethod.Get,fleet,captain.AccessToken,HttpStatusCode.Forbidden);
            await Expect(client,HttpMethod.Get,demand,staff.AccessToken,HttpStatusCode.Forbidden);
            var snapshot = await Read<FleetSnapshot>(client,HttpMethod.Get,fleet,staff.AccessToken);
            Assert.Equal(1,snapshot.Available);
            Assert.Equal(state.Zone,Assert.Single(snapshot.Zones).ZoneId);
            var heat = await Read<ZoneDemandMap>(client,HttpMethod.Get,demand,captain.AccessToken);
            Assert.Equal("high",Assert.Single(heat.Zones).Demand);
            await Expect(client,HttpMethod.Get,"/api/v1/demand-map?cityId="+Guid.NewGuid(),captain.AccessToken,HttpStatusCode.NotFound);
            state.Incomplete = true;
            await Expect(client,HttpMethod.Get,fleet,staff.AccessToken,HttpStatusCode.Conflict);
            state.Incomplete = false;

            // The real session middleware must reject suspended accounts even
            // while controlled authority ports would still permit their IDs.
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var account = await db.Set<UserAccount>().SingleAsync(x=>x.Id==staff.ActorId);
                account.Suspend();
                await db.SaveChangesAsync();
            }
            await Expect(client,HttpMethod.Get,locations,staff.AccessToken,HttpStatusCode.Unauthorized);
        }
        finally
        {
            if (created) await setup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<Session> Seed(WebApplication app,string role,params string[] permissions)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var account = new UserAccount(Guid.NewGuid(),IdentityTestHost.Phone(),role,DateTimeOffset.UtcNow);
        if (role=="control") account.SetPermissions(permissions);
        db.Add(account);
        var session=scope.ServiceProvider.GetRequiredService<SessionService>().Create(account);
        await db.SaveChangesAsync();
        return session;
    }
    private static async Task<HttpResponseMessage> Send(HttpClient client,HttpMethod method,string path,string? token,object? body)
    {
        using var request=new HttpRequestMessage(method,path);
        if (token is not null) request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        if (body is not null) request.Content=JsonContent.Create(body);
        return await client.SendAsync(request);
    }
    private static async Task Expect(HttpClient client,HttpMethod method,string path,string? token,HttpStatusCode expected,object? body=null)
    {
        using var response=await Send(client,method,path,token,body);
        Assert.Equal(expected,response.StatusCode);
    }
    private static async Task<T> Read<T>(HttpClient client,HttpMethod method,string path,string token,object? body=null)
    {
        using var response=await Send(client,method,path,token,body);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        return Wire.Decode<T>(await response.Content.ReadAsStringAsync());
    }

    public sealed class Facts
    {
        public Guid Rider,Captain,Staff,Zone;
        public Guid City {get;}=Guid.NewGuid();
        public Guid Trip {get;}=Guid.NewGuid();
        public DateTimeOffset Started;
        public bool RevokeTrip,RevokeCaptain,Incomplete;
        public CaptainLocationScope Scope => new(Captain,1,1,Started,"online");
    }
    public sealed class TripAuthority(Facts facts):ITripTrackingAuthority
    {
        public Task<TripTrackingScope?> ResolveAsync(AuthenticatedActor actor,Guid id,string operation,CancellationToken ct) =>
            Task.FromResult<TripTrackingScope?>(facts.RevokeTrip||id!=facts.Trip||
                (actor.Id!=facts.Rider&&actor.Id!=facts.Captain&&actor.Id!=facts.Staff)?null:
                new(facts.Trip,facts.Rider,facts.Captain,1,facts.Started,true,new(15.4,44.3)));
    }
    public sealed class CityAuthority(Facts facts):ICityGeographyAuthority
    {
        public Task<CityGeographyFacts?> ResolveAsync(AuthenticatedActor actor,Guid cityId,GeoCoordinate point,CancellationToken ct)=>
            Task.FromResult<CityGeographyFacts?>(cityId==facts.City?new(cityId,"صنعاء","YE",point,1):null);
    }
    public sealed class CaptainAuthority(Facts facts):ICaptainLocationAuthority
    {
        public Task<IReadOnlyList<CaptainLocationScope>> ListAsync(AuthenticatedActor actor,Guid? after,int take,CancellationToken ct)=>
            Task.FromResult<IReadOnlyList<CaptainLocationScope>>(actor.Id==facts.Staff&&after is null?[facts.Scope]:[]);
        public Task<CaptainLocationScope?> ResolveAsync(AuthenticatedActor actor,Guid id,GeoCoordinate point,CancellationToken ct)=>
            Task.FromResult<CaptainLocationScope?>(actor.Id==facts.Staff&&id==facts.Captain&&!facts.RevokeCaptain?facts.Scope:null);
    }
    public sealed class DemandAuthority(Facts facts):IFleetDemandAuthority
    {
        public Task<FleetDemandFacts?> ReadAsync(AuthenticatedActor actor,string operation,Guid? cityId,CancellationToken ct)=>
            Task.FromResult<FleetDemandFacts?>((actor.Id!=facts.Staff&&actor.Id!=facts.Captain)||(cityId.HasValue&&cityId!=facts.City)?null:
                new(1,DateTimeOffset.UtcNow,!facts.Incomplete,1,0,0,[new(facts.Zone,facts.City,"Approved test zone",1,1,2)]));
        public Task<bool> IsCurrentAsync(AuthenticatedActor actor,string operation,Guid? cityId,long revision,CancellationToken ct)=>Task.FromResult(!facts.Incomplete);
    }
    public sealed class RoadProvider:IRoadGeometryProvider
    {
        public Task<RouteGeometry> ComputeGeometryAsync(GeoCoordinate from,GeoCoordinate to,CancellationToken ct)=>
            Task.FromResult(new RouteGeometry([new(from.Latitude,from.Longitude),new(to.Latitude,to.Longitude)],1500,300,DateTimeOffset.UtcNow));
    }
}
