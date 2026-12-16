using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nuqla.Api.Composition;
using Nuqla.Api.Pricing;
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
        var isolated = new NpgsqlConnectionStringBuilder(connection)
        {
            Database = "nuqla_prc_storage_" + Guid.NewGuid().ToString("N") + "_test"
        };
        NuqlaDbContext.Configure(options, isolated.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);

        var created = false;
        try
        {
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
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                created = true;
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
                var pricing = new PricingService(new PricingRepository(db), work, clock, zoneGuard: ZoneGuard(db), fleetGuard: new PricingFleetCommitGuard(db, fleet));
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
            var presentation = Assert.Single(await verify.Set<FareQuotePresentation>().AsNoTracking().ToListAsync());
            Assert.Equal(stored.Id,presentation.QuoteId);
            Assert.Equal(io.Pickup.Label,presentation.PickupLabel);
            Assert.Equal(io.Pickup.FormattedAddress,presentation.PickupAddress);
            Assert.Equal(io.Destination.Label,presentation.DestinationLabel);
            Assert.Equal(io.Destination.FormattedAddress,presentation.DestinationAddress);
            Assert.Equal(results[0].CategoryName,presentation.CategoryName);
            Assert.Equal(results[0].PickupEtaMinSeconds,presentation.PickupEtaMinSeconds);
            Assert.Equal(results[0].PickupEtaMaxSeconds,presentation.PickupEtaMaxSeconds);
            var tamper=await Assert.ThrowsAsync<PostgresException>(()=>verify.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE pricing.fare_quote_presentation SET \"PickupLabel\" = 'wrong' WHERE \"QuoteId\" = {stored.Id}"));
            Assert.Equal(PostgresErrorCodes.CheckViolation,tamper.SqlState);
            Assert.Equal(io.Pickup.Label,(await verify.Set<FareQuotePresentation>().AsNoTracking().SingleAsync()).PickupLabel);
            Assert.Equal(1, await verify.IdempotencyRecords.CountAsync(x => x.ActorId == rider.Id && x.OperationId == "quoteFare"));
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
            // Use the opt-in HTTP composition on the actual migrated database.
            // Only the external road/approval and product-policy inputs are controlled.
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Nuqla"] = cs.ConnectionString;
            builder.AddNuqla();
            builder.Services.RemoveAll<TimeProvider>();
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.RemoveAll<ILocationProvider>();
            builder.Services.AddSingleton<ILocationProvider>(io);
            builder.Services.AddSingleton<IRoadRouteProvider>(io);
            builder.Services.AddScoped<IFleetCatalogStore>(sp => new EfFleetCatalogStore(sp.GetRequiredService<NuqlaDbContext>()));
            builder.Services.AddScoped<IFleetDutyStore>(sp => new EfFleetDutyStore(sp.GetRequiredService<NuqlaDbContext>()));
            builder.Services.AddSingleton<IFleetApprovalAuthority>(new MultiApproval(approved));
            builder.Services.AddScoped<IFleetEligibilitySource, CatalogEligibilitySource>();
            builder.Services.AddScoped<FleetDispatchService>();
            builder.Services.AddScoped<IZoneRepository, ZoneRepository>();
            builder.Services.AddScoped<ITrackingRepository, TrackingRepository>();
            builder.Services.AddScoped<IZoneCatalogReadFence, PostgresZoneCatalogReadFence>();
            builder.Services.AddScoped<IZoneEvidenceGuard, ZoneEvidenceGuard>();
            builder.Services.AddScoped<IFareGeography, FareGeographyService>();
            builder.Services.AddSingleton(new LocationAcceptancePolicy(TimeSpan.FromMinutes(1), TimeSpan.Zero, 50));
            builder.Services.AddScoped<IFleetGeography, FleetGeographyService>();
            var policy = new ControlledPolicy();
            builder.Services.AddSingleton<IFareRequestPolicyAuthority>(policy);
            var limits = new FareRequestLimits(TimeSpan.FromMinutes(5),
                TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), 20, 10);
            builder.Services.AddVerifiedFareRequests(limits);
            Assert.Throws<InvalidOperationException>(() => builder.Services.AddVerifiedFareRequests(limits));
            await using var app = builder.Build();
            app.UseExceptionHandler();
            app.UseRouting();
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();
            app.MapVerifiedFareRequests("quoteFare", "quoteFareOptions");
            await app.StartAsync();
            string token, captainToken;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
                token = sessions.Create(await db.Set<UserAccount>().SingleAsync(x => x.Id == rider.Id)).AccessToken;
                var captainId = approved.Keys.First();
                captainToken = sessions.Create(await db.Set<UserAccount>().SingleAsync(x => x.Id == captainId)).AccessToken;
                await db.SaveChangesAsync();
            }
            using var client = app.GetTestClient();
            async Task<HttpResponseMessage> Post(string path, FareRequest payload, string? bearer, string? key = null)
            {
                using var msg = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
                if (bearer is not null) msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
                if (key is not null) msg.Headers.Add("Idempotency-Key", key);
                return await client.SendAsync(msg);
            }
            const string quotePath = "/api/v1/fare-quotes";
            const string optionsPath = quotePath + "/options";
            using (var anonymous = await Post(optionsPath, request, null))
                Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            using (var wrongRole = await Post(optionsPath, request, captainToken))
                Assert.Equal(HttpStatusCode.Forbidden, wrongRole.StatusCode);
            Assert.Equal(0, io.RouteCalls);
            var wire = WireValidator.FromEmbeddedContract();
            async Task<FareOptions> Issue(FareRequest payload)
            {
                using var response = await Post(optionsPath, payload, token);
                response.EnsureSuccessStatusCode();
                Assert.True(response.Headers.CacheControl?.NoStore);
                return wire.Decode<FareOptions>(await response.Content.ReadAsStringAsync());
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
            var presentations=await verify.Set<FareQuotePresentation>().AsNoTracking().ToListAsync();
            Assert.Equal(2,presentations.Count);
            Assert.Equal(stored.Select(q=>q.Id).Order(),presentations.Select(p=>p.QuoteId).Order());
            Assert.All(presentations,p=>Assert.Equal(io.Pickup.FormattedAddress,p.PickupAddress));

            var selected = request with { CategoryId = a.Id };
            using (var noKey = await Post(quotePath, selected, token))
                Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
            using (var coupon = await Post(quotePath, selected with { CouponCode = "TEST" }, token, Guid.NewGuid().ToString("N")))
                Assert.Equal(HttpStatusCode.Conflict, coupon.StatusCode);
            var key = Guid.NewGuid().ToString("N");
            using var quoteResponse = await Post(quotePath, selected, token, key);
            quoteResponse.EnsureSuccessStatusCode();
            Assert.True(quoteResponse.Headers.CacheControl?.NoStore);
            var quote = wire.Decode<WireQuote>(await quoteResponse.Content.ReadAsStringAsync());
            Assert.Equal(490, quote.Amount.MinorUnits);
            var calls = io.RouteCalls;
            var policyCalls = policy.Calls;
            using var replayResponse = await Post(quotePath, selected, token, key);
            replayResponse.EnsureSuccessStatusCode();
            Assert.Equal(quote, wire.Decode<WireQuote>(await replayResponse.Content.ReadAsStringAsync()));
            Assert.Equal(calls, io.RouteCalls);
            Assert.Equal(policyCalls, policy.Calls);
            using var mismatch = await Post(quotePath, selected with { CategoryId = b.Id }, token, key);
            Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
            Assert.Equal(3, await verify.Set<StoredQuote>().CountAsync(q => q.RiderId == rider.Id));
            Assert.Equal(1, await verify.IdempotencyRecords.CountAsync(r => r.ActorId == rider.Id && r.OperationId == "quoteFare"));
            // MAP failure is a temporary dependency fault, not an empty fleet.
            // The canonical 503 Problem must never commit a partial quote or replay.
            var unavailableKey = Guid.NewGuid().ToString("N");
            io.Unavailable = true;
            using (var failedOptions = await Post(optionsPath, request, token))
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, failedOptions.StatusCode);
                Assert.Equal("maps_unavailable", wire.Decode<Problem>(await failedOptions.Content.ReadAsStringAsync()).Code);
                Assert.True(failedOptions.Headers.CacheControl?.NoStore);
            }
            using (var failedQuote = await Post(quotePath, selected, token, unavailableKey))
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, failedQuote.StatusCode);
                Assert.Equal("maps_unavailable", wire.Decode<Problem>(await failedQuote.Content.ReadAsStringAsync()).Code);
                Assert.True(failedQuote.Headers.CacheControl?.NoStore);
            }
            Assert.Equal(3, await verify.Set<StoredQuote>().CountAsync(q => q.RiderId == rider.Id));
            Assert.Equal(1, await verify.IdempotencyRecords.CountAsync(r => r.ActorId == rider.Id && r.OperationId == "quoteFare"));
            io.Unavailable = false;
            using (var recovered = await Post(quotePath, selected, token, unavailableKey))
            {
                recovered.EnsureSuccessStatusCode();
                Assert.Equal(490, wire.Decode<WireQuote>(await recovered.Content.ReadAsStringAsync()).Amount.MinorUnits);
            }
            Assert.Equal(4, await verify.Set<StoredQuote>().CountAsync(q => q.RiderId == rider.Id));
            Assert.Equal(2, await verify.IdempotencyRecords.CountAsync(r => r.ActorId == rider.Id && r.OperationId == "quoteFare"));
            calls = io.RouteCalls;
            policyCalls = policy.Calls;
            // Both routes share the existing map-work budget, even invalid requests.
            // No further provider work or persistence is permitted by a denied request.
            var rateLimited = false;
            for (var i = 0; i < 61; i++)
            {
                using var invalid = await Post(quotePath, selected, token);
                if (invalid.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    rateLimited = true;
                    break;
                }
                Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            }
            Assert.True(rateLimited);
            using var denied = await Post(optionsPath, request, token);
            Assert.Equal(HttpStatusCode.TooManyRequests, denied.StatusCode);
            Assert.Equal(calls, io.RouteCalls);
            Assert.Equal(policyCalls, policy.Calls);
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

    private sealed class ControlledPolicy : IFareRequestPolicyAuthority
    {
        public int Calls { get; private set; }
        public Task<FareRequestPolicy> ResolveAsync(AuthenticatedActor actor, FareRequest request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new FareRequestPolicy(2, false));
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
        public bool Unavailable { get; set; }
        public Address Pickup { get; } = new(Guid.NewGuid(), "pickup", "test pickup", new(-47.3, -125.2));
        public Address Destination { get; } = new(Guid.NewGuid(), "destination", "test destination", new(-47.4, -125.3));
        public Task<Address?> ReverseAsync(GeoPoint point, CancellationToken ct) =>
            Task.FromResult<Address?>(point == Pickup.Point ? Pickup : point == Destination.Point ? Destination : null);
        public Task<AddressPage> SearchAsync(PlaceQuery query, string? cursor, int limit, CancellationToken ct) =>
            Task.FromResult(new AddressPage([]));
        public Task<RoadRouteMetrics> ComputeAsync(GeoCoordinate origin, GeoCoordinate destination, CancellationToken ct)
        {
            Interlocked.Increment(ref routeCalls);
            if (Unavailable) throw new AppFault(503, "maps_unavailable", "خدمة تحديد المسار غير متاحة");
            if (origin != captain) Interlocked.Increment(ref tripRouteCalls);
            return Task.FromResult(origin == captain ? new RoadRouteMetrics(700, 45, now) : new RoadRouteMetrics(1500, 90, now));
        }
    }
}
