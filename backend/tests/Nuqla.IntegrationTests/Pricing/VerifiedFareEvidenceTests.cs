using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;

namespace Nuqla.IntegrationTests.Pricing;

public sealed class VerifiedFareEvidenceTests
{
    [PostgresFact]
    public async Task VerifiedEvidenceSurvivesReloadAndRejectsStaleChangedOrUnverifiedBooking()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        Assert.EndsWith("_test", new NpgsqlConnectionStringBuilder(connection).Database ?? "", StringComparison.Ordinal);
        NuqlaDbContext Context()
        {
            var options = new DbContextOptionsBuilder<NuqlaDbContext>();
            NuqlaDbContext.Configure(options, connection!);
            return new(options.Options);
        }
        var clock = new TestClock { Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero) };
        var rider = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
            100, 200, 60, 0, 30, 15000, 1250, clock.Now, true);
        var maxAge = TimeSpan.FromMinutes(1);
        var lifetime = TimeSpan.FromMinutes(5);
        FareRouteEvidence Evidence(long categoryVersion = 2, long zoneVersion = 3, double pickupLatitude = 15.3,
            int multiplier = 10000, Guid? destinationZone = null, DateTimeOffset? calculatedAt = null) =>
            new(tariff.ZoneId, zoneVersion, multiplier, destinationZone ?? tariff.ZoneId, zoneVersion, multiplier,
                categoryVersion, pickupLatitude, 44.2, 15.4, 44.3, calculatedAt ?? clock.Now);
        var context = new ResolvedFareContext(Guid.NewGuid(), Guid.NewGuid(), tariff.ZoneId, tariff.CategoryId,
            4, 1500, 90, false, Evidence());
        PricingService Service(NuqlaDbContext db) => new(new PricingRepository(db), new EfUnitOfWork(db), clock, new TestNoCouponBookingGuard(), new TestZoneCommitGuard(), new TestZoneCommitGuard());
        Guid id;
        await using (var db = Context())
        {
            await DatabaseMigrator.MigrateAsync(db);
            db.Add(tariff);
            await db.SaveChangesAsync();
            var service = Service(db);
            foreach (var invalid in new FareRouteEvidence?[] { null, Evidence(multiplier: 11000),
                Evidence(destinationZone: Guid.NewGuid()), Evidence(calculatedAt: clock.Now.AddSeconds(-61)),
                Evidence(calculatedAt: clock.Now.AddSeconds(1)) })
            {
                var fault = await Assert.ThrowsAsync<AppFault>(() =>
                    service.IssueVerifiedAsync(rider, context with { Evidence = invalid }, lifetime, maxAge, default));
                Assert.Equal(409, fault.Status);
            }
            var unconfigured = new PricingService(new PricingRepository(db), new EfUnitOfWork(db), clock);
            var denied = await Assert.ThrowsAsync<AppFault>(() =>
                unconfigured.IssueVerifiedAsync(rider, context, lifetime, maxAge, default));
            Assert.Equal(503, denied.Status);
            // Use a fresh scope after the rejected staged transaction.
            await using var fresh = Context();
            id = (await Service(fresh).IssueVerifiedAsync(rider, context, lifetime, maxAge, default)).Id;
        }

        await using (var db = Context())
        {
            var service = Service(db);
            var stored = await service.GetOwnedQuoteAsync(rider, id, default);
            Assert.NotNull(stored.RouteEvidence);
            Assert.True(stored.RouteEvidence.Matches(context.Evidence!));
            Assert.Equal(clock.Now, stored.RouteEvidence.CalculatedAt);
            var factsReader = new CouponFareFactsReader(new PricingRepository(db), clock);
            var facts = await factsReader.ReadOwnedAsync(rider.Id, id, default);
            Assert.NotNull(facts);
            Assert.Equal(490L, facts.GrossFareMinor);
            Assert.Equal("YER", facts.Currency);
            Assert.Equal(stored.ExpiresAt, facts.ExpiresAt);
            Assert.Null(await factsReader.ReadOwnedAsync(Guid.NewGuid(), id, default));
            Assert.Null(await factsReader.ReadOwnedAsync(rider.Id, Guid.NewGuid(), default));
            Assert.Null(await factsReader.ReadOwnedAsync(Guid.Empty, id, default));
            clock.Now = stored.ExpiresAt;
            Assert.Null(await factsReader.ReadOwnedAsync(rider.Id, id, default));
            clock.Now = stored.IssuedAt;
            clock.Now = clock.Now.AddSeconds(10);
            await using var tx = await new EfUnitOfWork(db).BeginAsync("test-verified:" + id, default);
            foreach (var changed in new[] { Evidence(categoryVersion: 3), Evidence(zoneVersion: 4),
                Evidence(pickupLatitude: 15.30001), Evidence(calculatedAt: clock.Now.AddSeconds(-61)) })
            {
                var fault = await Assert.ThrowsAsync<AppFault>(() => service.ConsumeVerifiedForBookingAsync(
                    rider, id, Guid.NewGuid(), context with { Evidence = changed }, 1, maxAge, default));
                Assert.Equal(409, fault.Status);
            }
            var bypass = await Assert.ThrowsAsync<AppFault>(() => service.ConsumeForBookingAsync(
                rider, id, Guid.NewGuid(), context with { Evidence = null }, 1, default));
            Assert.Equal(409, bypass.Status);
            var booking = Guid.NewGuid();
            var consumed = await service.ConsumeVerifiedForBookingAsync(rider, id, booking,
                context with { Evidence = Evidence() }, 1, maxAge, default);
            Assert.Equal(booking, consumed.ConsumedBookingId);
            await tx.CommitAsync(default);
        }
        await using var verify = Context();
        Assert.NotNull((await Service(verify).GetOwnedQuoteAsync(rider, id, default)).ConsumedBookingId);
        Assert.Null(await new CouponFareFactsReader(new PricingRepository(verify), clock)
            .ReadOwnedAsync(rider.Id, id, default));
    }
}
