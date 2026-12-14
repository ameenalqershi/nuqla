using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.IntegrationTests.Geography;

public sealed class MapContextTests
{
    private static readonly GeoPoint Point = new(15.35,44.2);
    private static AuthenticatedActor Actor(string role = "rider", params string[] permissions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), role, permissions);

    [Theory]
    [InlineData("rider")]
    [InlineData("captain")]
    [InlineData("control")]
    public async Task Returns_approved_city_and_exact_point_never_zone_name(string role)
    {
        var f = new Fixture();
        f.Cities.Facts = f.Cities.Facts with { StreetName = "شارع موثوق", DistrictName = null };
        var context = await f.Service.ResolveAsync(Actor(role, "map-01.getMapContext"), Point, default);
        Assert.Equal(f.Zone.CityId, context.CityId);
        Assert.Equal("صنعاء", context.CityName);
        Assert.Equal(Point, context.Point);
        Assert.Equal("شارع موثوق", context.StreetName);
        Assert.Null(context.DistrictName);
        Assert.Equal(2, f.Cities.Calls);
        Assert.Equal(3, f.Zones.Reads);
    }

    [Fact]
    public async Task Invalid_actor_or_point_is_rejected_before_any_geo_lookup()
    {
        var f = new Fixture();
        foreach (var actor in new[] { Actor("unknown"), Actor("control"), Actor() with {SessionId = Guid.Empty} })
            Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => f.Service.ResolveAsync(actor, Point, default))).Status);
        foreach (var point in new[] { new GeoPoint(91, 44), new GeoPoint(double.NaN, 44), new GeoPoint(15, 181) })
            Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => f.Service.ResolveAsync(Actor(), point, default))).Status);
        Assert.Equal(0, f.Zones.Reads);
        Assert.Equal(0, f.Cities.Calls);
    }

    [Fact]
    public async Task Outside_disabled_or_overlapping_zone_does_not_query_city()
    {
        var f = new Fixture();
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => f.Service.ResolveAsync(Actor(), new(10, 10), default))).Status);
        f.Zones.Items = [f.Zone.Revise(f.Zone.CityId, f.Zone.Name, f.Zone.Polygon, false, 10000)];
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => f.Service.ResolveAsync(Actor(), Point, default))).Status);
        f.Zones.Items = [f.Zone, new ServiceZone(Guid.NewGuid(), Guid.NewGuid(), "overlap", f.Zone.Polygon, true, 10000)];
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => f.Service.ResolveAsync(Actor(), Point, default))).Status);
        Assert.Equal(0, f.Cities.Calls);
    }

    [Fact]
    public async Task Denied_or_missing_city_is_not_disclosed()
    {
        var f = new Fixture();
        f.Cities.Denied = true;
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => f.Service.ResolveAsync(Actor("control", "map-01.getMapContext"), Point, default))).Status);
    }

    [Theory]
    [InlineData("wrong-city")]
    [InlineData("wrong-point")]
    [InlineData("foreign")]
    [InlineData("empty-name")]
    [InlineData("bad-version")]
    [InlineData("bad-street")]
    public async Task Invalid_authoritative_evidence_fails_closed(string flaw)
    {
        var f = new Fixture();
        f.Cities.Facts = flaw switch
        {
            "wrong-city" => f.Cities.Facts with { CityId = Guid.NewGuid() },
            "wrong-point" => f.Cities.Facts with { Point = new(15.4,44.2) },
            "foreign" => f.Cities.Facts with { CountryCode = "SA" },
            "empty-name" => f.Cities.Facts with { CityName = " " },
            "bad-version" => f.Cities.Facts with { Version = 0 },
            _ => f.Cities.Facts with { StreetName = "invalid\nname" }
        };
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => f.Service.ResolveAsync(Actor(), Point, default))).Status);
    }

    [Fact]
    public async Task Zone_changed_during_city_lookup_is_rejected()
    {
        var f = new Fixture();
        f.Cities.OnRead = () => f.Zones.Items = [f.Zone.Revise(f.Zone.CityId, "changed", f.Zone.Polygon, true, 10000)];
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => f.Service.ResolveAsync(Actor(), Point, default))).Status);
    }

    [Fact]
    public async Task Revoked_city_scope_during_zone_scan_is_not_disclosed()
    {
        var f=new Fixture();
        f.Zones.OnRead=()=> {if(f.Zones.Reads==2) f.Cities.Denied=true;};
        Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(()=>f.Service.ResolveAsync(
            Actor("control","map-01.getMapContext"),Point,default))).Status);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("street")]
    [InlineData("zone-version")]
    [InlineData("same-version-multiplier")]
    public async Task Changed_facts_during_final_city_recheck_are_rejected(string fault)
    {
        var f=new Fixture();
        f.Cities.OnRead=()=>
        {
            if(f.Cities.Calls!=2)return;
            switch(fault)
            {
                case "version": f.Cities.Facts=f.Cities.Facts with{Version=2};break;
                case "street": f.Cities.Facts=f.Cities.Facts with{StreetName="Changed"};break;
                case "zone-version":
                    f.Zones.Items=[f.Zone.Revise(f.Zone.CityId,f.Zone.Name,f.Zone.Polygon,true,10000)];break;
                case "same-version-multiplier":
                    f.Zones.Items=[new ServiceZone(f.Zone.Id,f.Zone.CityId,f.Zone.Name,f.Zone.Polygon,true,12000,f.Zone.Version)];break;
            }
        };
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>f.Service.ResolveAsync(
            Actor(),Point,default))).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Incomplete_catalog_never_discloses_city_and_reports_maps_unavailable(bool finalScan)
    {
        var f = new Fixture();
        // The test port deliberately ignores its keyset cursor. A full page
        // repeated by a broken repository must never be treated as complete,
        // even when the requested point already matched an enabled zone.
        var incomplete = new[] { f.Zone }.Concat(Enumerable.Range(0,99)
            .Select(_ => new ServiceZone(Guid.NewGuid(),f.Zone.CityId,"Disabled",
                f.Zone.Polygon,false,10000))).ToArray();
        if (finalScan)
            f.Zones.OnRead = () => { if (f.Zones.Reads == 3) f.Zones.Items = incomplete; };
        else
            f.Zones.Items = incomplete;
        var fault = await Assert.ThrowsAsync<AppFault>(() =>
            f.Service.ResolveAsync(Actor(),Point,default));
        Assert.Equal(503,fault.Status);
        Assert.Equal("maps_unavailable",fault.Code);
        Assert.Equal(finalScan ? 2 : 0,f.Cities.Calls);
        Assert.Equal(finalScan ? 4 : 2,f.Zones.Reads);
    }

    private sealed class Fixture
    {
        public ServiceZone Zone { get; } = new(Guid.NewGuid(), Guid.NewGuid(), "Zone A",
            [new(15,44),new(15,45),new(16,45),new(16,44)],true,10000);
        public ZonesPort Zones { get; }
        public CityPort Cities { get; }
        public MapContextService Service { get; }
        public Fixture()
        {
            Zones = new() { Items = [Zone] };
            Cities = new(new(Zone.CityId,"صنعاء","YE",new(Point.Latitude,Point.Longitude),1));
            Service = new(Zones,Cities);
        }
    }

    private sealed class CityPort(CityGeographyFacts initial) : ICityGeographyAuthority
    {
        public CityGeographyFacts Facts { get; set; } = initial;
        public bool Denied { get; set; }
        public int Calls { get; private set; }
        public Action? OnRead { get; set; }
        public Task<CityGeographyFacts?> ResolveAsync(AuthenticatedActor actor, Guid cityId, GeoCoordinate point, CancellationToken ct)
        {
            Calls++;
            OnRead?.Invoke();
            return Task.FromResult<CityGeographyFacts?>(Denied ? null : Facts);
        }
    }

    private sealed class ZonesPort : IZoneRepository
    {
        public ServiceZone[] Items { get; set; } = [];
        public int Reads { get; private set; }
        public Action? OnRead { get; set; }
        public Task<IReadOnlyList<ServiceZone>> ListAsync(Guid? cityId, Guid? after, int take, CancellationToken ct)
        {
            Reads++;
            OnRead?.Invoke();
            return Task.FromResult<IReadOnlyList<ServiceZone>>(Items.OrderBy(z=>z.Id).Take(take).ToArray());
        }
        public Task<ServiceZone?> GetAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public void Add(ServiceZone zone) => throw new NotSupportedException();
        public void Replace(ServiceZone zone) => throw new NotSupportedException();
    }
}
