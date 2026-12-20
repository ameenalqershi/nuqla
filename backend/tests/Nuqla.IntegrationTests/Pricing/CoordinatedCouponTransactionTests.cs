using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Geography;
using Nuqla.Application.Fleet;
using Nuqla.Application.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence.Configurations;
using Nuqla.Infrastructure.Pricing;
using Nuqla.Infrastructure.Promotions;

namespace Nuqla.IntegrationTests.Pricing;

// The actual scoped NuqlaDbContext and concrete repositories, with test-only promotion
// mapping in a disposable schema. No production migration or policy is inferred.
public sealed class CoordinatedCouponTransactionTests
{
    private static readonly string Schema = "pricing_binding_test_" + Guid.NewGuid().ToString("N");

    public sealed class IsolatedModel(ModelCustomizerDependencies dependencies)
        : RelationalModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);
            if (modelBuilder.Model.FindEntityType(typeof(VersionedPromotion)) is null)
                PromotionConfiguration.Configure(modelBuilder, Schema);
            // Proposed serial migration constraint: immutable quote, exact owner and gross.
            // This test-only model does not alter the production migration chain.
            modelBuilder.Entity<FareQuote>()
                .HasAlternateKey(q => new { q.Id, q.RiderId, q.AmountMinorUnits });
            modelBuilder.Entity<QuotedCoupon>().HasOne<FareQuote>().WithMany()
                .HasForeignKey(b => new { b.QuoteId, b.RiderId, b.GrossFareMinor })
                .HasPrincipalKey(q => new { q.Id, q.RiderId, q.AmountMinorUnits })
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<CouponRedemption>().HasOne<QuotedCoupon>().WithMany()
                .HasForeignKey(r => new { r.QuoteId, r.RiderId, r.GrossFareMinor })
                .HasPrincipalKey(b => new { b.QuoteId, b.RiderId, b.GrossFareMinor })
                .OnDelete(DeleteBehavior.Restrict);
            foreach (var entity in modelBuilder.Model.GetEntityTypes())
                if (entity.GetTableName() is not null) entity.SetSchema(Schema);
        }
    }

    private sealed class Approval(Guid captain, Guid vehicle) : IFleetApprovalAuthority
    {
        public Task<bool> CaptainApprovedAsync(Guid captainId, CancellationToken ct) =>
            Task.FromResult(captainId == captain);
        public Task<bool> VehicleDocumentsVerifiedAsync(Guid captainId, Guid vehicleId, long detailsVersion, CancellationToken ct) =>
            Task.FromResult(captainId == captain && vehicleId == vehicle && detailsVersion == 1);
    }

    private sealed class TripFacts : IRiderCouponTripFactsSource
    {
        public Task<RiderCouponTripFacts> ReadAsync(Guid riderId, CancellationToken ct) =>
            Task.FromResult(new RiderCouponTripFacts(riderId, 0, false));
    }

    [PostgresFact]
    public Task QuoteBindingAndRedemptionParticipateInSamePricingTransaction() => RunAsync(true);

    [PostgresFact]
    public Task ActualSerialMigrationsSupportSameContextCouponTransaction() => RunAsync(false);

    private static async Task RunAsync(bool proposedConstraints)
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        Assert.EndsWith("_test", new NpgsqlConnectionStringBuilder(raw).Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        var cs = new NpgsqlConnectionStringBuilder(raw);
        if (!proposedConstraints)
            cs.Database = "nuqla_prc_eng_" + Guid.NewGuid().ToString("N") + "_test";
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        if (proposedConstraints)
            options.ReplaceService<IModelCustomizer, IsolatedModel>();
        NuqlaDbContext Context() => new(options.Options);
        var now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        var clock = new TestClock { Now = now };
        var actor = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var category = new FleetCategory(Guid.NewGuid(), "Test category", 4, true, null);
        var captain = Guid.NewGuid();
        var vehicle = new RegisteredVehicle(Guid.NewGuid(), captain, category, "Make", "Model", "Test", "White", 4, 2020);
        vehicle.Review(1, true, category, true);
        var duty = new CaptainDuty(captain);
        duty.GoOnline(1, true, vehicle.Eligibility(category, true), now);
        var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), category.Id, 1,
            100, 200, 60, 0, 30, 15000, 1250, now, true);
        var route = new ResolvedFareContext(Guid.NewGuid(), Guid.NewGuid(), tariff.ZoneId, tariff.CategoryId,
            4, 1500, 90, false, new(tariff.ZoneId, 1, 10000, tariff.ZoneId, 1, 10000, 1,
                15.3, 44.2, 15.4, 44.3, now));
        // The quotes start in a zone of the offer's city.
        var city = Guid.NewGuid();
        var campaign = new VersionedPromotion(new PromotionTerms(Guid.NewGuid(), "TEST", "Test",
            now.AddMinutes(-1), now.AddMinutes(10), true, DiscountKind.Percentage,
            PromotionEligibility.All, 1000, null, null, 1, null, city));
        (PricingService Pricing, CoordinatedCouponFareParticipant Participant) Services(NuqlaDbContext db)
        {
            var work = new EfUnitOfWork(db);
            var repo = new PricingRepository(db);
            var promotions = new PromotionRepository(db, new TripFacts(),
                new CouponQuoteFactsAdapter(new CouponFareFactsReader(repo, clock)),
                proposedConstraints ? Coverage.PromotionCityData.Zones((tariff.ZoneId, city)) : null);
            var bindings = new CouponQuoteBindingStore(db);
            var coupons = new PersistedCouponBookingParticipant(
                new CouponBookingService(promotions, clock, DiscountRounding.NearestTiesUp), bindings);
            IPricingZoneCommitGuard guard = proposedConstraints ? new TestZoneCommitGuard() :
                new PricingZoneCommitGuard(db, new ZoneEvidenceGuard(new ZoneRepository(db),
                    new PostgresZoneCatalogReadFence(db)));
            var catalog = new EfFleetCatalogStore(db);
            var dispatch = new FleetDispatchService(catalog, new EfFleetDutyStore(db),
                new CatalogEligibilitySource(catalog, new Approval(captain, vehicle.Id)), clock);
            IPricingFleetCommitGuard fleetGuard = proposedConstraints ? new TestZoneCommitGuard() :
                new PricingFleetCommitGuard(db, dispatch);
            var pricing = new PricingService(repo, work, clock, new PromotionBookingCouponGuard(bindings, coupons), guard, fleetGuard);
            return (pricing, new(pricing, coupons));
        }
        CoordinatedCouponFareParticipant Participant(NuqlaDbContext db) => Services(db).Participant;
        await using var connection = new NpgsqlConnection(cs.ConnectionString);
        var created = false;
        try
        {
            await using (var seed = Context())
            {
                if (proposedConstraints)
                {
                    await connection.OpenAsync();
                    Assert.All(seed.Model.GetEntityTypes().Where(x => x.GetTableName() is not null),
                        x => Assert.Equal(Schema, x.GetSchema()));
                    await using var ddl = new NpgsqlCommand(seed.Database.GenerateCreateScript(), connection);
                    await ddl.ExecuteNonQueryAsync();
                }
                else
                {
                    await seed.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                    created = true;
                    await DatabaseMigrator.MigrateAsync(seed);
                    Assert.Empty(await seed.Database.GetPendingMigrationsAsync());
                    Assert.False(seed.Database.HasPendingModelChanges());
                }
                if (!proposedConstraints)
                {
                    await using var zones = await new EfUnitOfWork(seed).BeginAsync(ZoneCatalogTransaction.LockKey, default);
                    seed.AddRange(category, vehicle, new FleetDutyRecord(duty),
                        new UserAccount(captain, IdentityTestHost.Phone(), "captain", now),
                        new UserAccount(actor.Id, IdentityTestHost.Phone(), "rider", now));
                    new ZoneRepository(seed).Add(new ServiceZone(tariff.ZoneId, city, "Coupon zone",
                        [new(15,44),new(15,45),new(16,45),new(16,44)], true, 10000));
                    await zones.CommitAsync(default);
                }
                seed.AddRange(tariff, campaign);
                await seed.SaveChangesAsync();
            }
            async Task<Guid> Issue(bool commit)
            {
                await using var db = Context();
                await using var tx = await new EfUnitOfWork(db).BeginAsync("qualification:coupon:" + actor.Id, default);
                var (quote, binding) = await Participant(db).StageIssueAsync(actor, route, "TEST",
                    TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), default);
                Assert.Equal(490L, quote.AmountMinorUnits);
                Assert.Equal(49L, binding.DiscountMinor);
                Assert.Equal(441L, binding.NetFareMinor);
                Assert.Equal(quote.Id, binding.QuoteId);
                if (!proposedConstraints)
                {
                    await using var competing = Context();
                    await using var writer = await competing.Database.BeginTransactionAsync();
                    var blocked = await Assert.ThrowsAsync<PostgresException>(() =>
                        competing.Database.ExecuteSqlRawAsync("LOCK TABLE geography.service_zones IN ROW EXCLUSIVE MODE NOWAIT"));
                    Assert.Equal(PostgresErrorCodes.LockNotAvailable, blocked.SqlState);
                    await writer.RollbackAsync();
                    await using var categoryWriter = await competing.Database.BeginTransactionAsync();
                    var categoryBlocked = await Assert.ThrowsAsync<PostgresException>(() =>
                        competing.Database.ExecuteSqlRawAsync("LOCK TABLE fleet.vehicle_categories IN ROW EXCLUSIVE MODE NOWAIT"));
                    Assert.Equal(PostgresErrorCodes.LockNotAvailable, categoryBlocked.SqlState);
                    await categoryWriter.RollbackAsync();
                }
                await db.SaveChangesAsync();
                if (commit) await tx.CommitAsync(default);
                return quote.Id;
            }
            if (!proposedConstraints)
            {
                await using (var db = Context())
                {
                    await using var tx = await new EfUnitOfWork(db).BeginAsync("qualification:bad-zone", default);
                    var wrong = route with { Evidence = new FareRouteEvidence(tariff.ZoneId, 2, 10000,
                        tariff.ZoneId, 2, 10000, 1, 15.3, 44.2, 15.4, 44.3, now) };
                    var fault = await Assert.ThrowsAsync<AppFault>(() => Participant(db).StageIssueAsync(actor,
                        wrong, "TEST", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), default));
                    Assert.Equal(409, fault.Status);
                    // Roll back staged quote and binding together.
                }
                await using var verify = Context();
                Assert.Empty(await verify.Set<FareQuote>().ToListAsync());
                Assert.Empty(await verify.Set<QuotedCoupon>().ToListAsync());
            }
            await Issue(false);
            await using (var verify = Context())
            {
                Assert.Empty(await verify.Set<FareQuote>().ToListAsync());
                Assert.Empty(await verify.Set<QuotedCoupon>().ToListAsync());
            }
            var first = await Issue(true);
            var second = await Issue(true); // preview binding does not reserve quota
            await using (var db = Context())
            {
                await using var tx = await new EfUnitOfWork(db).BeginAsync("qualification:bypass:" + first, default);
                var services = Services(db);
                var bypass = await Assert.ThrowsAsync<AppFault>(() => services.Pricing.ConsumeVerifiedForBookingAsync(
                    actor, first, Guid.NewGuid(), route, 1, TimeSpan.FromMinutes(1), default));
                Assert.Equal(409, bypass.Status);
                // A failed plain attempt must not stage quote consumption or redemption.
                await tx.CommitAsync(default);
            }
            Guid ordinary;
            await using (var db = Context())
                ordinary = (await Services(db).Pricing.IssueVerifiedAsync(actor, route, TimeSpan.FromMinutes(5),
                    TimeSpan.FromMinutes(1), default)).Id;
            {
                // Database must reject malformed associations even if application checks
                // are bypassed. Each attempt uses a fresh transaction and context.
                foreach (var invalid in new[]
                {
                    new QuotedCoupon(campaign.Id, 1, "TEST", ordinary, Guid.NewGuid(), 490, 49, now.AddMinutes(5)),
                    new QuotedCoupon(campaign.Id, 1, "TEST", ordinary, actor.Id, 491, 49, now.AddMinutes(5)),
                    new QuotedCoupon(campaign.Id, 1, "TEST", Guid.NewGuid(), actor.Id, 490, 49, now.AddMinutes(5))
                })
                {
                    await using var db = Context();
                    db.Add(invalid);
                    var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                    Assert.Equal(PostgresErrorCodes.ForeignKeyViolation,
                        Assert.IsType<PostgresException>(error.InnerException).SqlState);
                }
                await using (var db = Context())
                {
                    // A valid quote without binding cannot have a coupon redemption.
                    db.Add(new CouponRedemption(campaign.Id, 1, ordinary, actor.Id, Guid.NewGuid(),
                        490, 49, false, now));
                    var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                    Assert.Equal(PostgresErrorCodes.ForeignKeyViolation,
                        Assert.IsType<PostgresException>(error.InnerException).SqlState);
                }
            }
            await using (var db = Context())
            {
                await using var tx = await new EfUnitOfWork(db).BeginAsync("qualification:missing-binding:" + ordinary, default);
                var missing = await Assert.ThrowsAsync<AppFault>(() => Participant(db).StageBookingAsync(actor, ordinary,
                    Guid.NewGuid(), route, 1, TimeSpan.FromMinutes(1), default));
                Assert.Equal(409, missing.Status);
                await tx.CommitAsync(default);
            }
            await using (var db = Context())
            {
                await using var tx = await new EfUnitOfWork(db).BeginAsync("qualification:plain:" + ordinary, default);
                var quote = await Services(db).Pricing.ConsumeVerifiedForBookingAsync(actor, ordinary, Guid.NewGuid(),
                    route, 1, TimeSpan.FromMinutes(1), default);
                Assert.NotNull(quote.ConsumedBookingId);
                // Roll back so the quota assertion below remains independent.
            }

            async Task<bool> Consume(Guid id, bool commit)
            {
                await using var db = Context();
                await using var tx = await new EfUnitOfWork(db).BeginAsync("qualification:booking:" + id, default);
                try
                {
                    var booking = Guid.NewGuid();
                    var (quote, redemption) = proposedConstraints
                        ? await Participant(db).StageBookingAsync(actor, id, booking, route, 1, TimeSpan.FromMinutes(1), default)
                        : await Participant(db).StageAssignedBookingAsync(actor, id, booking, route, 1,
                            TimeSpan.FromMinutes(1), async (q, ct) =>
                            {
                                var catalog = new EfFleetCatalogStore(db);
                                var dispatch = new FleetDispatchService(catalog, new EfFleetDutyStore(db),
                                    new CatalogEligibilitySource(catalog, new Approval(captain, vehicle.Id)), clock);
                                await dispatch.StageAssignmentAsync(captain, booking, q.CategoryId, 1,
                                    new FleetAssignmentEvidence(vehicle.Id, q.RouteEvidence!.CategoryVersion,
                                        duty.Snapshot.Version), TimeSpan.FromMinutes(1), ct);
                            }, default);
                    Assert.NotNull(redemption);
                    Assert.Equal(booking, quote.ConsumedBookingId);
                    Assert.Equal(booking, redemption.BookingId);
                    Assert.Equal(49L, redemption.DiscountMinor);
                    await db.SaveChangesAsync();
                    if (commit) await tx.CommitAsync(default);
                    return true;
                }
                catch (AppFault fault) when (fault.Status == 409) { return false; }
            }
            Assert.True(await Consume(first, false));
            await using (var verify = Context())
            {
                Assert.Empty(await verify.Set<CouponRedemption>().ToListAsync());
                Assert.All(await verify.Set<FareQuote>().ToListAsync(), q => Assert.Null(q.ConsumedBookingId));
                if (!proposedConstraints)
                    Assert.Equal(DutyState.Online, (await new EfFleetDutyStore(verify).ReadAsync(captain, default)).Snapshot.State);
            }
            var outcomes = await Task.WhenAll(Consume(first, true), Consume(second, true));
            Assert.Single(outcomes, success => success);
            await using var final = Context();
            var used = Assert.Single(await final.Set<CouponRedemption>().ToListAsync());
            var quotes = await final.Set<FareQuote>().ToListAsync();
            var consumed = Assert.Single(quotes, q => q.ConsumedBookingId.HasValue);
            Assert.Equal(used.QuoteId, consumed.Id);
            Assert.Equal(used.BookingId, consumed.ConsumedBookingId);
            Assert.Equal(2, await final.Set<QuotedCoupon>().CountAsync());
            if (!proposedConstraints)
            {
                var assigned = (await new EfFleetDutyStore(final).ReadAsync(captain, default)).Snapshot;
                Assert.Equal(DutyState.Busy, assigned.State);
                Assert.Equal(used.BookingId, assigned.AssignedTrip);
            }
            Assert.False(await Consume(consumed.Id, true));
            if (!proposedConstraints)
            {
                await using (var writer = Context())
                {
                    await using var tx = await new EfUnitOfWork(writer).BeginAsync(ZoneCatalogTransaction.LockKey, default);
                    var zones = new ZoneRepository(writer);
                    var zone = await zones.GetAsync(tariff.ZoneId, default);
                    Assert.NotNull(zone);
                    zones.Replace(zone.Revise(zone.CityId, zone.Name, zone.Polygon, true, 10000));
                    await tx.CommitAsync(default);
                }
                await using (var db = Context())
                {
                    await using var tx = await new EfUnitOfWork(db).BeginAsync("qualification:stale-booking", default);
                    var stale = await Assert.ThrowsAsync<AppFault>(() => Services(db).Pricing.ConsumeVerifiedForBookingAsync(
                        actor, ordinary, Guid.NewGuid(), route, 1, TimeSpan.FromMinutes(1), default));
                    Assert.Equal(409, stale.Status);
                    await tx.CommitAsync(default);
                }
                await using var verify = Context();
                Assert.Null((await verify.Set<FareQuote>().SingleAsync(q => q.Id == ordinary)).ConsumedBookingId);
                await using (var writer = Context())
                {
                    await using var tx = await new EfUnitOfWork(writer).BeginAsync(FleetTransaction.LockKey, default);
                    var changed = await new EfFleetCatalogStore(writer).CategoryAsync(category.Id, default);
                    Assert.NotNull(changed);
                    changed.Update(changed.Version, changed.Name, changed.Seats, true, changed.Requirements);
                    await tx.CommitAsync(default);
                }
                await using (var staleCategory = Context())
                {
                    var catalog = new EfFleetCatalogStore(staleCategory);
                    var fleet = new FleetDispatchService(catalog, new EfFleetDutyStore(staleCategory),
                        new CatalogEligibilitySource(catalog, new Approval(captain, vehicle.Id)), clock);
                    await using var tx = await new EfUnitOfWork(staleCategory).BeginAsync(PricingService.TariffLock, default);
                    var fault = await Assert.ThrowsAsync<AppFault>(() =>
                        new PricingFleetCommitGuard(staleCategory, fleet).RequireCurrentAsync(category.Id, 1, 4, default));
                    Assert.Equal(412, fault.Status);
                }
            }
        }
        finally
        {
            if (proposedConstraints && connection.State == System.Data.ConnectionState.Open)
            {
                using var identifiers = new NpgsqlCommandBuilder();
                await using var cleanup = new NpgsqlCommand("DROP SCHEMA IF EXISTS " +
                    identifiers.QuoteIdentifier(Schema) + " CASCADE", connection);
                await cleanup.ExecuteNonQueryAsync();
            }
            else if (created)
            {
                await using var cleanup = Context();
                await cleanup.Database.EnsureDeletedAsync();
            }
        }
    }
}
