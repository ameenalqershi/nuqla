using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;
using StoredQuote = Nuqla.Domain.Pricing.FareQuote;
using WireQuote = Nuqla.Contracts.V1.FareQuote;

namespace Nuqla.IntegrationTests.Pricing;

// Qualification-only: actual serial production EF mappings, migrations, stores and
// application services. Google and not-yet-implemented CAP-01 review authority
// are controlled external inputs, not claims of live provider qualification.
public sealed class CoordinatedFareStorageTests
{
    [PostgresFact]
    public async Task PersistedFleetAndGeographyDriveIdempotentVerifiedQuote()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        Assert.EndsWith("_test", new NpgsqlConnectionStringBuilder(connection).Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, connection!);
        NuqlaDbContext Context() => new(options.Options);

        var now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        var clock = new TestClock { Now = now };
        var rider = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var captain = Guid.NewGuid();
        var category = new FleetCategory(Guid.NewGuid(), "Qualification category", 4, true, null);
        // Synthetic coordinates isolated from other test fixtures.
        var zone = new ServiceZone(Guid.NewGuid(), Guid.NewGuid(), "Qualification zone",
            [new(-48, -126), new(-48, -125), new(-47, -125), new(-47, -126)], true, 10000);
        var vehicle = new RegisteredVehicle(Guid.NewGuid(), captain, category, "Make", "Model", "Test", "White", 4, 2020);
        vehicle.Review(1, true, category, true);
        var duty = new CaptainDuty(captain);
        duty.GoOnline(1, true, vehicle.Eligibility(category, true), now);
        var point = new GeoCoordinate(-47.31, -125.21);
        var io = new ControlledProvider(now, point);
        var request = new FareRequest(io.Pickup, io.Destination, category.Id);
        var tariff = new FareTariff(Guid.NewGuid(), zone.Id, category.Id, 1,
            100, 200, 60, 0, 30, 15000, 1250, now, true);
        await using (var db = Context())
        {
            await DatabaseMigrator.MigrateAsync(db);
            var work = new EfUnitOfWork(db);
            await using (var tx = await work.BeginAsync(FleetTransaction.LockKey, default))
            {
                db.AddRange(category, vehicle, new FleetDutyRecord(duty), tariff);
                db.Add(new UserAccount(captain, IdentityTestHost.Phone(), "captain", now));
                db.Add(new UserAccount(rider.Id, IdentityTestHost.Phone(), "rider", now));
                new ZoneRepository(db).Add(zone);
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({TrackingTransaction.LockKey(captain)}, 0))");
                await new TrackingRepository(db).StoreLatestAsync(captain, new(point, now, 5, 1), default);
                await tx.CommitAsync(default);
            }
        }

        async Task<WireQuote> Issue(string key, bool approved)
        {
            await using var db = Context();
            var work = new EfUnitOfWork(db);
            var catalog = new EfFleetCatalogStore(db);
            var fleet = new FleetDispatchService(catalog, new EfFleetDutyStore(db),
                new CatalogEligibilitySource(catalog, new Approval(captain, vehicle.Id, approved)), clock);
            var zones = new ZoneRepository(db);
            var maps = new FareGeographyService(io, zones, io);
            var estimates = new FleetGeographyService(new TrackingRepository(db), zones, io,
                new LocationAcceptancePolicy(TimeSpan.FromMinutes(1), TimeSpan.Zero, 50), clock);
            var resolver = new CoordinatedFareContextResolver(maps, fleet, estimates, clock);
            var pricing = new PricingService(new PricingRepository(db), work, clock, zoneGuard: ZoneGuard(db), fleetGuard: new PricingFleetCommitGuard(db, catalog));
            var command = new FareQuoteCommand(pricing, new IdempotentCommand(db, work, clock));
            return await command.ExecuteAsync(rider, key, request, async ct =>
            {
                var resolved = await resolver.ResolveAsync(rider, request, 2, false,
                    TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), 20, ct);
                return new VerifiedQuoteInput(resolved.Fare, resolved.CategoryName,
                    resolved.PickupEtaMinSeconds, resolved.PickupEtaMaxSeconds);
            }, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), default);
        }
        var key = Guid.NewGuid().ToString("N");
        var results = await Task.WhenAll(Issue(key, true), Issue(key, true));
        Assert.Equal(results[0], results[1]);
        Assert.Equal(new Money(490, "YER"), results[0].Amount);
        Assert.Equal(45, results[0].PickupEtaMinSeconds);
        Assert.Equal(45, results[0].PickupEtaMaxSeconds);
        Assert.Equal(category.Name, results[0].CategoryName);
        Assert.Equal(2, io.RouteCalls);
        Assert.Equal(results[0], await Issue(key, false)); // original response, not a new availability promise
        Assert.Equal(2, io.RouteCalls);
        var denied = await Assert.ThrowsAsync<AppFault>(() => Issue(Guid.NewGuid().ToString("N"), false));
        Assert.Equal(409, denied.Status);
        await using var verify = Context();
        var stored = Assert.Single(await verify.Set<StoredQuote>().AsNoTracking().Where(q => q.RiderId == rider.Id).ToListAsync());
        Assert.Equal(results[0].Id, stored.Id);
        Assert.Equal(zone.Id, stored.RouteEvidence!.PickupZoneId);
        Assert.Equal(category.Version, stored.RouteEvidence.CategoryVersion);
        Assert.Equal(1, await verify.IdempotencyRecords.CountAsync(x => x.ActorId == rider.Id && x.OperationId == "quoteFare"));
    }

    [PostgresFact]
    public async Task MultiCategoryOptionsUseOneTripRouteAndActualFleetCatalog()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_prc_options_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        var clock = new TestClock { Now = now };
        var rider = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var zone = new ServiceZone(Guid.NewGuid(), Guid.NewGuid(), "Qualification zone",
            [new(-48, -126), new(-48, -125), new(-47, -125), new(-47, -126)], true, 10000);
        var point = new GeoCoordinate(-47.31, -125.21);
        var io = new ControlledProvider(now, point);
        var request = new FareRequest(io.Pickup, io.Destination);
        var a = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var b = new FleetCategory(Guid.NewGuid(), "Large", 6, true, null);
        var empty = new FleetCategory(Guid.NewGuid(), "Unavailable", 4, true, null);
        var approved = new Dictionary<Guid, Guid>();
        var created = false;
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                created = true;
                await DatabaseMigrator.MigrateAsync(db);
                await using var tx = await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey, default);
                db.AddRange(a, b, empty);
                db.Add(new UserAccount(rider.Id, IdentityTestHost.Phone(), "rider", now));
                new ZoneRepository(db).Add(zone);
                foreach (var category in new[] { a, b })
                {
                    var captain = Guid.NewGuid();
                    var vehicle = new RegisteredVehicle(Guid.NewGuid(), captain, category,
                        "Make", "Model", "Test", "White", category.Seats, 2020);
                    vehicle.Review(1, true, category, true);
                    var duty = new CaptainDuty(captain);
                    duty.GoOnline(1, true, vehicle.Eligibility(category, true), now);
                    approved.Add(captain, vehicle.Id);
                    db.AddRange(vehicle, new FleetDutyRecord(duty),
                        new UserAccount(captain, IdentityTestHost.Phone(), "captain", now),
                        new FareTariff(Guid.NewGuid(), zone.Id, category.Id, 1,
                            category == a ? 100 : 200, category == a ? 200 : 300, 60,
                            0, 30, 15000, 1250, now, true));
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT pg_advisory_xact_lock(hashtextextended({TrackingTransaction.LockKey(captain)}, 0))");
                    await new TrackingRepository(db).StoreLatestAsync(captain, new(point, now, 5, 1), default);
                }
                await tx.CommitAsync(default);
            }
            async Task<FareOptions> Issue(FareRequest payload)
            {
                await using var db = Context();
                var catalog = new EfFleetCatalogStore(db);
                var fleet = new FleetDispatchService(catalog, new EfFleetDutyStore(db),
                    new CatalogEligibilitySource(catalog, new MultiApproval(approved)), clock);
                var zones = new ZoneRepository(db);
                var resolver = new CoordinatedFareContextResolver(new FareGeographyService(io, zones, io), fleet,
                    new FleetGeographyService(new TrackingRepository(db), zones, io,
                        new LocationAcceptancePolicy(TimeSpan.FromMinutes(1), TimeSpan.Zero, 50), clock), clock);
                var pricing = new PricingService(new PricingRepository(db), new EfUnitOfWork(db), clock, zoneGuard: ZoneGuard(db), fleetGuard: new PricingFleetCommitGuard(db, catalog));
                return await new FareOptionsService(pricing).IssueAsync(rider, payload, ct =>
                    resolver.ResolveOptionsAsync(rider, payload, catalog, 2, false, 10,
                        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), 20, ct),
                    10, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), default);
            }
            var result = await Issue(request);
            Assert.Equal(2, result.Quotes.Count);
            Assert.Equal(490, result.Quotes.Single(q => q.CategoryId == a.Id).Amount.MinorUnits);
            Assert.Equal(740, result.Quotes.Single(q => q.CategoryId == b.Id).Amount.MinorUnits);
            Assert.All(result.Quotes, q => Assert.Equal(45, q.PickupEtaMinSeconds));
            Assert.Equal(1, io.TripRouteCalls);
            Assert.Equal(3, io.RouteCalls); // one trip route plus one pickup route per available category
            Assert.Empty((await Issue(request with { CategoryId = empty.Id })).Quotes);
            await using var verify = Context();
            var stored = await verify.Set<StoredQuote>().AsNoTracking().Where(q => q.RiderId == rider.Id).ToListAsync();
            Assert.Equal(2, stored.Count);
            Assert.Single(stored.Select(q => q.IssuedAt).Distinct());
            Assert.All(stored, q => Assert.Equal(zone.Id, q.RouteEvidence!.PickupZoneId));
        }
        finally
        {
            if (created)
            {
                await using var cleanup = Context();
                await cleanup.Database.EnsureDeletedAsync();
            }
        }
    }

    private sealed class MultiApproval(IReadOnlyDictionary<Guid, Guid> approved) : IFleetApprovalAuthority
    {
        public Task<bool> CaptainApprovedAsync(Guid captainId, CancellationToken ct) =>
            Task.FromResult(approved.ContainsKey(captainId));
        public Task<bool> VehicleDocumentsVerifiedAsync(Guid captainId, Guid vehicleId, long detailsVersion, CancellationToken ct) =>
            Task.FromResult(approved.TryGetValue(captainId, out var vehicle) && vehicle == vehicleId && detailsVersion == 1);
    }

    private static IPricingZoneCommitGuard ZoneGuard(NuqlaDbContext db) =>
        new PricingZoneCommitGuard(db, new ZoneEvidenceGuard(new ZoneRepository(db),
            new PostgresZoneCatalogReadFence(db)));

    private sealed class Approval(Guid captain, Guid vehicle, bool approved) : IFleetApprovalAuthority
    {
        public Task<bool> CaptainApprovedAsync(Guid captainId, CancellationToken ct) =>
            Task.FromResult(approved && captainId == captain);
        public Task<bool> VehicleDocumentsVerifiedAsync(Guid captainId, Guid vehicleId, long detailsVersion, CancellationToken ct) =>
            Task.FromResult(approved && captainId == captain && vehicleId == vehicle && detailsVersion == 1);
    }

    private sealed class ControlledProvider(DateTimeOffset now, GeoCoordinate captain) : ILocationProvider, IRoadRouteProvider
    {
        private int routeCalls, tripRouteCalls;
        public int TripRouteCalls => tripRouteCalls;
        public int RouteCalls => routeCalls;
        public Address Pickup { get; } = new(Guid.NewGuid(), "pickup", "test pickup", new(-47.3, -125.2));
        public Address Destination { get; } = new(Guid.NewGuid(), "destination", "test destination", new(-47.4, -125.3));
        public Task<Address?> ReverseAsync(GeoPoint point, CancellationToken ct) =>
            Task.FromResult<Address?>(point == Pickup.Point ? Pickup : point == Destination.Point ? Destination : null);
        public Task<AddressPage> SearchAsync(PlaceQuery query, string? cursor, int limit, CancellationToken ct) =>
            Task.FromResult(new AddressPage([]));
        public Task<RoadRouteMetrics> ComputeAsync(GeoCoordinate origin, GeoCoordinate destination, CancellationToken ct)
        {
            Interlocked.Increment(ref routeCalls);
            if (origin != captain) Interlocked.Increment(ref tripRouteCalls);
            return Task.FromResult(origin == captain ? new RoadRouteMetrics(700, 45, now) : new RoadRouteMetrics(1500, 90, now));
        }
    }
}
