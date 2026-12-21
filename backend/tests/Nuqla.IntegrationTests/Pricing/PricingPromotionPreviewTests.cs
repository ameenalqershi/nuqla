using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Persistence.Configurations;
using Nuqla.Infrastructure.Pricing;
using Nuqla.Infrastructure.Promotions;

namespace Nuqla.IntegrationTests.Pricing;

// Qualification only. Real pricing persistence and real promotion repository, isolated
// promotion schema. Preview is nonbinding, not a booking/discount settlement test.
// Trip facts are controlled because TRP-01 authority is not implemented yet.
public sealed class PricingPromotionPreviewTests
{
    private static readonly string Schema = "pricing_promo_test_" + Guid.NewGuid().ToString("N");
    private sealed class PromotionContext(DbContextOptions<PromotionContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model) => PromotionConfiguration.Configure(model, Schema);
    }
    private sealed class TripFacts : IRiderCouponTripFactsSource
    {
        public Task<RiderCouponTripFacts> ReadAsync(Guid riderId, CancellationToken ct) =>
            Task.FromResult(new RiderCouponTripFacts(riderId, 0, false));
    }

    [PostgresFact]
    public async Task RealPromotionPreviewUsesPersistedGrossFareAndCannotLeakOrReserveQuotes()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        Assert.EndsWith("_test", new NpgsqlConnectionStringBuilder(connection).Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, connection!);
        var promoOptions = new DbContextOptionsBuilder<PromotionContext>().UseNpgsql(connection!).Options;
        var now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        var clock = new TestClock { Now = now };
        var actor = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var city = Guid.NewGuid();
        var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
            100, 200, 60, 0, 30, 15000, 1250, now, true);
        var evidence = new FareRouteEvidence(tariff.ZoneId, 1, 10000, tariff.ZoneId, 1, 10000, 1,
            15.3, 44.2, 15.4, 44.3, now);
        var route = new ResolvedFareContext(Guid.NewGuid(), Guid.NewGuid(), tariff.ZoneId, tariff.CategoryId,
            4, 1500, 90, false, evidence);
        await using var priceDb = new NuqlaDbContext(options.Options);
        await DatabaseMigrator.MigrateAsync(priceDb);
        priceDb.Add(tariff);
        await priceDb.SaveChangesAsync();
        var pricing = new PricingService(new PricingRepository(priceDb), new EfUnitOfWork(priceDb), clock, new TestNoCouponBookingGuard(), new TestZoneCommitGuard(), new TestZoneCommitGuard());
        var quote = await pricing.IssueVerifiedAsync(actor, route, TimeSpan.FromMinutes(5),
            TimeSpan.FromMinutes(1), default);
        await using var promoDb = new PromotionContext(promoOptions);
        try
        {
            await promoDb.Database.ExecuteSqlRawAsync(promoDb.Database.GenerateCreateScript());
            promoDb.Add(new VersionedPromotion(new PromotionTerms(Guid.NewGuid(), "TEST", "Test",
                now.AddMinutes(-1), now.AddMinutes(10), true, DiscountKind.Percentage,
                PromotionEligibility.All, 1000, null, null, 1, null, city)));
            await promoDb.SaveChangesAsync();
            var adapter = new CouponQuoteFactsAdapter(new CouponFareFactsReader(new PricingRepository(priceDb), clock));
            var service = new CouponCheckService(new PromotionRepository(promoDb, new TripFacts(), adapter,
                Coverage.PromotionCityData.Zones((tariff.ZoneId, city))),
                clock, DiscountRounding.NearestTiesUp);
            var request = new CouponCheck("TEST", quote.Id);
            var preview = await service.CheckAsync(actor, request, default);
            Assert.True(preview.Eligible);
            Assert.Equal(new Money(49, "YER"), preview.Discount);
            Assert.Equal(490L, quote.AmountMinorUnits);
            Assert.Equal(preview, await service.CheckAsync(actor, request, default));
            var foreign = await service.CheckAsync(actor with { Id = Guid.NewGuid() }, request, default);
            var missing = await service.CheckAsync(actor, request with { QuoteId = Guid.NewGuid() }, default);
            Assert.False(foreign.Eligible);
            Assert.Equal("quote_not_found", foreign.ReasonCode);
            Assert.Equal(foreign, missing);
            clock.Now = quote.ExpiresAt;
            Assert.False((await service.CheckAsync(actor, request, default)).Eligible);
            clock.Now = now;
            await using (var tx = await new EfUnitOfWork(priceDb).BeginAsync("preview-test:" + quote.Id, default))
            {
                await pricing.ConsumeVerifiedForBookingAsync(actor, quote.Id, Guid.NewGuid(), route, 1,
                    TimeSpan.FromMinutes(1), default);
                await tx.CommitAsync(default);
            }
            Assert.False((await service.CheckAsync(actor, request, default)).Eligible);
            Assert.Empty(await promoDb.Set<CouponRedemption>().ToListAsync());
        }
        finally
        {
            await using var db = new NpgsqlConnection(connection);
            await db.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var cleanup = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", db);
            await cleanup.ExecuteNonQueryAsync();
        }
    }
}
