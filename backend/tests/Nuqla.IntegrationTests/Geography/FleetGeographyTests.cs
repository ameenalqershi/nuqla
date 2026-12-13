using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Domain.Geography;

namespace Nuqla.IntegrationTests.Geography;

public sealed class FleetGeographyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
    private static readonly GeoCoordinate Pickup = new(15.4,44.3);
    private static readonly GeoCoordinate CaptainPoint = new(15.35,44.2);
    private static LocationObservation Observation(DateTimeOffset at, long sequence = 1, double accuracy = 10) =>
        new(CaptainPoint, at, accuracy, sequence);
    private static ServiceZone Zone(bool enabled = true) => new(Guid.NewGuid(), Guid.NewGuid(), "Test",
        [new(15,44), new(15,45), new(16,45), new(16,44)], enabled, 10000, 2);
    private static FleetGeographyService Service(Tracking tracking, Zones zones, Roads roads) =>
        new(tracking, zones, roads, new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2), 50), new Clock());

    [Fact]
    public async Task Fresh_accepted_location_and_provider_eta_are_bound_to_candidate_and_version()
    {
        var captain = Guid.NewGuid();
        var row = Observation(Now.AddSeconds(-4), 7);
        var tracking = new Tracking(captain, row);
        var zone = Zone();
        var roads = new Roads();
        var estimate = await Service(tracking,new Zones(zone),roads).GetPickupEstimateAsync(captain,Pickup,default);
        Assert.NotNull(estimate);
        Assert.Equal(captain,estimate.CaptainId);
        Assert.Equal(zone.Id,estimate.ZoneId);
        Assert.Equal(2,estimate.ZoneVersion);
        Assert.Equal(row.Sequence,estimate.LocationSequence);
        Assert.Equal(row.RecordedAt,estimate.LocationRecordedAt);
        Assert.Equal(1234,estimate.DistanceMeters);
        Assert.Equal(321,estimate.DurationSeconds);
        Assert.Equal(Now,estimate.CalculatedAt);
        Assert.Equal(CaptainPoint,roads.Origin);
        Assert.Equal(Pickup,roads.Destination);
        Assert.Equal(2,tracking.Reads);
    }

    [Fact]
    public async Task Absent_stale_future_inaccurate_disabled_and_ambiguous_locations_have_no_estimate()
    {
        var captain = Guid.NewGuid();
        var roads = new Roads();
        var zone = Zone();
        foreach (var row in new LocationObservation?[]
        { null, Observation(Now.AddSeconds(-31)), Observation(Now.AddSeconds(1)), Observation(Now,accuracy:51) })
        {
            var service = Service(new Tracking(captain,row),new Zones(zone),roads);
            Assert.Null(await service.GetPickupEstimateAsync(captain,Pickup,default));
        }
        var valid = new Tracking(captain,Observation(Now));
        Assert.Null(await Service(valid,new Zones(Zone(false)),roads).GetPickupEstimateAsync(captain,Pickup,default));
        Assert.Null(await Service(valid,new Zones(zone,Zone()),roads).GetPickupEstimateAsync(captain,Pickup,default));
        Assert.Null(await Service(valid,new Zones(zone),roads).GetPickupEstimateAsync(Guid.NewGuid(),Pickup,default));
        Assert.Equal(0,roads.Calls);
    }

    [Fact]
    public async Task Location_changed_during_routing_is_not_advertised_as_fresh()
    {
        var captain = Guid.NewGuid();
        var tracking = new Tracking(captain,Observation(Now));
        var roads = new Roads {OnCompute = () => tracking.Row = Observation(Now,2)};
        Assert.Null(await Service(tracking,new Zones(Zone()),roads).GetPickupEstimateAsync(captain,Pickup,default));
        Assert.Equal(1,roads.Calls);
    }

    [Theory]
    [InlineData("revision")]
    [InlineData("disable")]
    [InlineData("overlap")]
    [InlineData("pickup-zone-only")]
    public async Task Changed_captain_or_pickup_zone_during_route_produces_no_estimate(string change)
    {
        var captain = Guid.NewGuid();
        var left = new ServiceZone(Guid.NewGuid(),Guid.NewGuid(),"Captain zone",
            [new(15,44),new(15,44.25),new(16,44.25),new(16,44)],true,10000);
        var right = new ServiceZone(Guid.NewGuid(),left.CityId,"Pickup zone",
            [new(15,44.25),new(15,45),new(16,45),new(16,44.25)],true,10000);
        var zones = new Zones(left,right);
        var roads = new Roads {OnCompute = () => zones.Items = change switch
        {
            "revision" => [left.Revise(left.CityId,left.Name,left.Polygon,true,11000),right],
            "disable" => [left,right.Revise(right.CityId,right.Name,right.Polygon,false,10000)],
            "overlap" => [left,right,Zone()],
            _ => [left,right.Revise(right.CityId,right.Name,right.Polygon,true,11000)]
        }};
        Assert.Null(await Service(new Tracking(captain,Observation(Now)),zones,roads)
            .GetPickupEstimateAsync(captain,Pickup,default));
        Assert.Equal(1,roads.Calls);
    }

    [Fact]
    public async Task Gps_changed_during_second_zone_scan_is_not_advertised()
    {
        var captain = Guid.NewGuid();
        var tracking = new Tracking(captain,Observation(Now));
        var zones = new Zones(Zone()) {OnRead = reads =>
        {
            if (reads == 2) tracking.Row = Observation(Now,2);
        }};
        Assert.Null(await Service(tracking,zones,new Roads()).GetPickupEstimateAsync(captain,Pickup,default));
    }

    [Fact]
    public async Task Invalid_route_does_not_generate_an_eta()
    {
        var captain = Guid.NewGuid();
        var roads = new Roads {Metrics = new(0,0,Now)};
        var fault = await Assert.ThrowsAsync<AppFault>(() =>
            Service(new Tracking(captain,Observation(Now)),new Zones(Zone()),roads)
                .GetPickupEstimateAsync(captain,Pickup,default));
        Assert.Equal(503,fault.Status);
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class Tracking(Guid captainId, LocationObservation? observation) : ITrackingRepository
    {
        public LocationObservation? Row { get; set; } = observation;
        public int Reads { get; private set; }
        public Task<LocationObservation?> GetLatestAsync(Guid id, CancellationToken ct)
        { Reads++; return Task.FromResult(id == captainId ? Row : null); }
        public Task RequireWriteTransactionAsync(Guid captainId, CancellationToken ct) => Task.CompletedTask;
        public Task StoreLatestAsync(Guid id, LocationObservation row, CancellationToken ct) => throw new NotSupportedException();
    }
    private sealed class Zones(params ServiceZone[] zones) : IZoneRepository
    {
        public ServiceZone[] Items { get; set; } = zones;
        public Action<int>? OnRead { get; init; }
        private int reads;
        public Task<IReadOnlyList<ServiceZone>> ListAsync(Guid? cityId, Guid? after, int take, CancellationToken ct)
        {
            OnRead?.Invoke(++reads);
            return Task.FromResult<IReadOnlyList<ServiceZone>>(Items.Where(z => !after.HasValue || z.Id.CompareTo(after.Value) > 0).OrderBy(z => z.Id).Take(take).ToArray());
        }
        public Task<ServiceZone?> GetAsync(Guid id,CancellationToken ct) => throw new NotSupportedException();
        public void Add(ServiceZone zone) => throw new NotSupportedException();
        public void Replace(ServiceZone zone) => throw new NotSupportedException();
    }
    private sealed class Roads : IRoadRouteProvider
    {
        public RoadRouteMetrics Metrics { get; init; } = new(1234,321,Now);
        public Action? OnCompute { get; init; }
        public int Calls { get; private set; }
        public GeoCoordinate Origin { get; private set; }
        public GeoCoordinate Destination { get; private set; }
        public Task<RoadRouteMetrics> ComputeAsync(GeoCoordinate origin, GeoCoordinate destination, CancellationToken ct)
        { Origin = origin; Destination = destination; Calls++; OnCompute?.Invoke(); return Task.FromResult(Metrics); }
    }
}
