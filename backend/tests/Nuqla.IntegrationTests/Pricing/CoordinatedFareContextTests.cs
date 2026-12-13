using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;

namespace Nuqla.IntegrationTests.Pricing;

// Concrete CAP and MAP application services; only external I/O ports are controlled.
// This is not a live Google or production PostgreSQL test.
public sealed class CoordinatedFareContextTests
{
    [Fact]
    public async Task UsesCanonicalGeographyAndEligibleFleetAndRejectsUnavailableOrUnapprovedInputs()
    {
        var data = new Data();
        var clock = new TestClock { Now = data.Now };
        var geography = new FareGeographyService(data, data, data);
        var fleet = new FleetDispatchService(data, data, data, clock);
        var etas = new FleetGeographyService(data, data, data,
            new LocationAcceptancePolicy(TimeSpan.FromMinutes(1), TimeSpan.Zero, 50), clock);
        var resolver = new CoordinatedFareContextResolver(geography, fleet, etas, clock);
        var rider = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var request = new FareRequest(data.Pickup, data.Destination, data.Category.Id);
        Task<CoordinatedFareContext> Resolve(FareRequest r) => resolver.ResolveAsync(rider, r, 2, false,
            TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), 20, default);
        var result = await Resolve(request);
        Assert.Equal(data.Category.Name, result.CategoryName);
        Assert.Equal(4, result.Fare.Seats);
        Assert.Equal(1500L, result.Fare.DistanceMeters);
        Assert.Equal(90, result.Fare.DurationSeconds);
        Assert.Equal(45, result.PickupEtaMinSeconds);
        Assert.Equal(45, result.PickupEtaMaxSeconds);
        Assert.Equal(data.Zone.Id, result.Fare.Evidence!.PickupZoneId);
        Assert.Equal(data.Zone.Version, result.Fare.Evidence.PickupZoneVersion);
        Assert.Equal(data.Category.Version, result.Fare.Evidence.CategoryVersion);

        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            Resolve(request with { CouponCode = "UNAPPROVED" }))).Status);
        data.Approved = false;
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Resolve(request))).Status);
        data.Approved = true;
        clock.Now = data.Now.AddMinutes(2);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Resolve(request))).Status);
        clock.Now = data.Now;
        data.Zone = data.Zone.Revise(data.Zone.CityId, data.Zone.Name, data.Zone.Polygon, true, 11000);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Resolve(request))).Status);
    }

    [Fact]
    public async Task OptionsDiscardPickupEtaThatExpiresDuringFinalCatalogRecheck()
    {
        var data = new Data();
        var clock = new TestClock { Now = data.Now };
        data.Observation = new(data.Observation.Point, data.Now.AddSeconds(-50), 5, 1);
        var geography = new FareGeographyService(data, data, data);
        var fleet = new FleetDispatchService(data, data, data, clock);
        var etas = new FleetGeographyService(data, data, data,
            new LocationAcceptancePolicy(TimeSpan.FromMinutes(1), TimeSpan.Zero, 50), clock);
        var resolver = new CoordinatedFareContextResolver(geography, fleet, etas, clock);
        var rider = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var request = new FareRequest(data.Pickup, data.Destination, data.Category.Id);
        // At the final catalog read, the trip route is still fresh but the
        // candidate's previously accepted GPS observation has aged out.
        data.CategoryRead = count =>
        {
            if (count >= 4) clock.Now = data.Now.AddSeconds(15);
        };
        var results = await resolver.ResolveOptionsAsync(rider, request, data, 2, false, 10,
            TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), 20, default);
        Assert.True(data.CategoryReads >= 4);
        Assert.Empty(results);
    }

    private sealed class Data : ILocationProvider, IZoneRepository, IRoadRouteProvider, ITrackingRepository,
        IFleetCatalogStore, IFleetDutyStore, IFleetEligibilitySource
    {
        public DateTimeOffset Now { get; } = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        public Address Pickup { get; } = new(Guid.NewGuid(), "pickup", "pickup test", new(15.3, 44.2));
        public Address Destination { get; } = new(Guid.NewGuid(), "destination", "destination test", new(15.4, 44.3));
        public FleetCategory Category { get; } = new(Guid.NewGuid(), "test category", 4, true, null);
        public ServiceZone Zone { get; set; } = new(Guid.NewGuid(), Guid.NewGuid(), "test zone",
            [new(15, 44), new(15, 45), new(16, 45), new(16, 44)], true, 10000);
        public bool Approved { get; set; } = true;
        public int CategoryReads { get; private set; }
        public Action<int>? CategoryRead { get; set; }
        public LocationObservation Observation { get; set; }
        private readonly CaptainDuty duty;
        private readonly FleetVehicle vehicle;
        public Data()
        {
            duty = new(Guid.NewGuid());
            vehicle = new(Guid.NewGuid(), duty.CaptainId, Category.Id, 4, VehicleApproval.Approved);
            duty.GoOnline(1, true, vehicle, Now);
            Observation = new(new(15.31, 44.21), Now, 5, 1);
        }
        public Task<Address?> ReverseAsync(GeoPoint point, CancellationToken ct) =>
            Task.FromResult<Address?>(point == Pickup.Point ? Pickup : point == Destination.Point ? Destination : null);
        public Task<AddressPage> SearchAsync(PlaceQuery query, string? cursor, int limit, CancellationToken ct) =>
            Task.FromResult(new AddressPage([]));
        public Task<IReadOnlyList<ServiceZone>> ListAsync(Guid? cityId, Guid? after, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ServiceZone>>([Zone]);
        public Task<ServiceZone?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult<ServiceZone?>(Zone);
        public void Add(ServiceZone zone) => throw new NotSupportedException();
        public void Replace(ServiceZone zone) => throw new NotSupportedException();
        public Task<RoadRouteMetrics> ComputeAsync(GeoCoordinate origin, GeoCoordinate destination, CancellationToken ct) =>
            Task.FromResult(origin == Observation.Point ? new RoadRouteMetrics(700, 45, Now) : new RoadRouteMetrics(1500, 90, Now));
        public Task<LocationObservation?> GetLatestAsync(Guid captainId, CancellationToken ct) =>
            Task.FromResult<LocationObservation?>(captainId == duty.CaptainId ? Observation : null);
        public Task RequireWriteTransactionAsync(Guid captainId, CancellationToken ct) => throw new NotSupportedException();
        public Task StoreLatestAsync(Guid captainId, LocationObservation observation, CancellationToken ct) => throw new NotSupportedException();
        public Task<FleetCategory?> CategoryAsync(Guid id, CancellationToken ct)
        {
            CategoryReads++;
            CategoryRead?.Invoke(CategoryReads);
            return Task.FromResult<FleetCategory?>(id == Category.Id ? Category : null);
        }
        public Task<RegisteredVehicle?> VehicleForCaptainAsync(Guid captainId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FleetCategory>> CategoriesAsync(Guid? after, int take, bool enabledOnly, CancellationToken ct) => throw new NotSupportedException();
        public void Add(RegisteredVehicle vehicle) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> OnlineCaptainIdsAsync(Guid categoryId, Guid? after, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>([duty.CaptainId]);
        public Task<CaptainDuty> LoadAsync(Guid captainId, CancellationToken ct) => Task.FromResult(duty);
        public Task StageAsync(CaptainDuty d, long version, CancellationToken ct) => throw new NotSupportedException();
        Task<FleetEligibility?> IFleetEligibilitySource.GetAsync(Guid captainId, CancellationToken ct) =>
            Task.FromResult<FleetEligibility?>(new(Approved, vehicle));
    }
}
