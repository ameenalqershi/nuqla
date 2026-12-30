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

    [Fact]
    public async Task Captain_standing_at_the_pickup_is_estimated_without_an_empty_road_route()
    {
        var captain = Guid.NewGuid();
        // The provider has no route from a place to itself and answers with an error.
        var roads = new Roads {OnCompute = () => throw new AppFault(503,"maps_unavailable","No route")};
        var zones = new Zones(Zone());
        async Task<PickupEstimate?> From(GeoCoordinate point) =>
            await Service(new Tracking(captain,new(point,Now,10,1)),zones,roads).GetPickupEstimateAsync(captain,Pickup,default);
        var same = await From(Pickup);
        Assert.Equal((1L,1),(same!.DistanceMeters,same.DurationSeconds));
        var row = new LocationObservation(Pickup,Now,10,1);
        var fence = new Fence(captain,row);
        await new PickupLocationCommitGuard(fence,fence,zones,new(TimeSpan.FromSeconds(30),TimeSpan.Zero,50),new Clock())
            .RequireCurrentAsync(same,Pickup,default);
        var beside = await From(new(15.4001,44.3));
        Assert.Equal((12L,3),(beside!.DistanceMeters,beside.DurationSeconds));
        Assert.Equal(0,roads.Calls);
        // Farther away the road still decides, and its failure is not hidden.
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>From(new(15.4004,44.3)))).Status);
        Assert.Equal(1,roads.Calls);
    }

    [Fact]
    public async Task Original_pickup_estimate_passes_commit_guard_without_recomputing_route()
    {
        var captain = Guid.NewGuid();
        var row = Observation(Now.AddSeconds(-4), 7);
        var zone = Zone();
        var roads = new Roads();
        var zones = new Zones(zone);
        var estimate = Assert.IsType<PickupEstimate>(await Service(new Tracking(captain,row),zones,roads)
            .GetPickupEstimateAsync(captain,Pickup,default));
        var fence = new Fence(captain,row);
        var guard = new PickupLocationCommitGuard(fence,fence,zones,
            new(TimeSpan.FromSeconds(30),TimeSpan.Zero,50),new Clock());
        await guard.RequireCurrentAsync(estimate,Pickup,default);
        Assert.Equal(new[]{"zone","location"},fence.Calls);
        Assert.Equal(1,roads.Calls);
    }

    [Theory]
    [InlineData("reconstructed")]
    [InlineData("captain")]
    [InlineData("sequence")]
    [InlineData("metrics")]
    [InlineData("pickup")]
    public async Task Unbound_or_substituted_estimate_is_rejected_before_touching_fences(string fault)
    {
        var captain = Guid.NewGuid();
        var row = Observation(Now.AddSeconds(-4),7);
        var zones = new Zones(Zone());
        var estimate = Assert.IsType<PickupEstimate>(await Service(new Tracking(captain,row),zones,new Roads())
            .GetPickupEstimateAsync(captain,Pickup,default));
        var pickup = Pickup;
        switch(fault)
        {
            case "reconstructed":
                estimate = new(estimate.CaptainId,estimate.ZoneId,estimate.ZoneVersion,
                    estimate.LocationRecordedAt,estimate.LocationSequence,estimate.DistanceMeters,
                    estimate.DurationSeconds,estimate.CalculatedAt); break;
            case "captain": estimate=estimate with{CaptainId=Guid.NewGuid()};break;
            case "sequence":estimate=estimate with{LocationSequence=8};break;
            case "metrics":estimate=estimate with{DistanceMeters=1};break;
            case "pickup":pickup=new(15.45,44.3);break;
        }
        var fence = new Fence(captain,row);
        var guard = new PickupLocationCommitGuard(fence,fence,zones,
            new(TimeSpan.FromSeconds(30),TimeSpan.Zero,50),new Clock());
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>guard.RequireCurrentAsync(
            estimate,pickup,default))).Status);
        Assert.Empty(fence.Calls);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("same-sequence-changed-point")]
    [InlineData("pickup-zone")]
    [InlineData("expired-during-scan")]
    public async Task Changed_persisted_evidence_or_elapsed_time_rejects_final_assignment_check(string fault)
    {
        var captain=Guid.NewGuid();
        var row=Observation(Now.AddSeconds(-4),7);
        var left=new ServiceZone(Guid.NewGuid(),Guid.NewGuid(),"Captain zone",
            [new(15,44),new(15,44.25),new(16,44.25),new(16,44)],true,10000);
        var right=new ServiceZone(Guid.NewGuid(),left.CityId,"Pickup zone",
            [new(15,44.25),new(15,45),new(16,45),new(16,44.25)],true,10000);
        var clock=new Clock();
        var zones=new Zones(left,right){OnRead=reads=>
        {
            if(fault=="expired-during-scan" && reads==3) clock.Current=Now.AddSeconds(31);
        }};
        var roads=new Roads();
        var estimate=Assert.IsType<PickupEstimate>(await Service(new Tracking(captain,row),zones,roads)
            .GetPickupEstimateAsync(captain,Pickup,default));
        var fence=new Fence(captain,fault switch
        {
            "missing"=>null,
            "same-sequence-changed-point"=>new LocationObservation(new(15.36,44.2),
                row.RecordedAt,row.AccuracyMeters,row.Sequence),
            _=>row
        });
        if(fault=="pickup-zone")
            zones.Items=[left,right.Revise(right.CityId,right.Name,right.Polygon,true,11000)];
        var guard=new PickupLocationCommitGuard(fence,fence,zones,
            new(TimeSpan.FromSeconds(30),TimeSpan.Zero,50),clock);
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>guard.RequireCurrentAsync(
            estimate,Pickup,default))).Status);
        Assert.Equal(new[]{"zone","location"},fence.Calls);
        Assert.Equal(1,roads.Calls);
    }

    private sealed class Fence(Guid captain, LocationObservation? row)
        : IPickupLocationReadFence, IZoneCatalogReadFence
    {
        public List<string> Calls {get;}=[];
        public Task RequireAsync(CancellationToken ct)
        {Calls.Add("zone");return Task.CompletedTask;}
        public Task<LocationObservation?> LockLatestAsync(Guid captainId,CancellationToken ct)
        {
            Assert.Equal(captain,captainId);
            Assert.Equal(new[]{"zone"},Calls);
            Calls.Add("location");
            return Task.FromResult(row);
        }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = Now;
        public override DateTimeOffset GetUtcNow() => Current;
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
