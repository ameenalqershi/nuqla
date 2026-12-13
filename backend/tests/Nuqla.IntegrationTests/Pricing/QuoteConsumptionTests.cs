using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;

namespace Nuqla.IntegrationTests.Pricing;

public sealed class QuoteConsumptionTests
{
    [PostgresFact]
    public async Task ConsumptionRequiresCallerTransactionRollsBackAndAllowsOnlyOneConcurrentBooking()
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
        var route = new ResolvedFareContext(Guid.NewGuid(), Guid.NewGuid(), tariff.ZoneId, tariff.CategoryId, 4, 1500, 90, false);
        PricingService Service(NuqlaDbContext db) => new(new PricingRepository(db), new EfUnitOfWork(db), clock, new TestNoCouponBookingGuard());
        Guid quoteId;
        await using (var db = Context())
        {
            await DatabaseMigrator.MigrateAsync(db);
            db.Add(tariff);
            await db.SaveChangesAsync();
            quoteId = (await Service(db).IssueResolvedAsync(rider, route, TimeSpan.FromMinutes(5), default)).Id;
        }
        await using (var db = Context())
        {
            await using var wrongIsolation = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Service(db).ConsumeForBookingAsync(rider, quoteId, Guid.NewGuid(), route, 1, default));
            await wrongIsolation.RollbackAsync();
        }
        await using (var db = Context())
        {
            var service = Service(db);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.ConsumeForBookingAsync(rider, quoteId, Guid.NewGuid(), route, 1, default));
            await using var tx = await new EfUnitOfWork(db).BeginAsync("test-rollback:" + quoteId, default);
            var unconfigured = new PricingService(new PricingRepository(db), new EfUnitOfWork(db), clock);
            var unavailable = await Assert.ThrowsAsync<AppFault>(() =>
                unconfigured.ConsumeForBookingAsync(rider, quoteId, Guid.NewGuid(), route, 1, default));
            Assert.Equal(503, unavailable.Status);
            Assert.Null((await service.GetOwnedQuoteAsync(rider, quoteId, default)).ConsumedBookingId);
            var wrongRoute = await Assert.ThrowsAsync<AppFault>(() =>
                service.ConsumeForBookingAsync(rider, quoteId, Guid.NewGuid(), route with { DestinationId = Guid.NewGuid() }, 1, default));
            Assert.Equal(409, wrongRoute.Status);
            var foreign = await Assert.ThrowsAsync<AppFault>(() =>
                service.ConsumeForBookingAsync(rider with { Id = Guid.NewGuid() }, quoteId, Guid.NewGuid(), route, 1, default));
            Assert.Equal(404, foreign.Status);
            await service.ConsumeForBookingAsync(rider, quoteId, Guid.NewGuid(), route, 1, default);
            await db.SaveChangesAsync();
            // Deliberately do not commit: the quote must remain usable if the booking transaction fails.
        }
        await using (var db = Context())
            Assert.Null((await Service(db).GetOwnedQuoteAsync(rider, quoteId, default)).ConsumedBookingId);

        // The promotion authority may block while waiting for its catalog lock.
        // Simulate elapsed time at that boundary while using real pricing storage.
        await using (var db = Context())
        {
            var original = clock.Now;
            await using var tx = await new EfUnitOfWork(db).BeginAsync("test-expiry:" + quoteId, default);
            var service = new PricingService(new PricingRepository(db), new EfUnitOfWork(db), clock,
                new DelayGuard(() => clock.Now = original.AddMinutes(5)));
            var expired = await Assert.ThrowsAsync<AppFault>(() =>
                service.ConsumeForBookingAsync(rider, quoteId, Guid.NewGuid(), route, 1, default));
            Assert.Equal(409, expired.Status);
            Assert.Null((await service.GetOwnedQuoteAsync(rider, quoteId, default)).ConsumedBookingId);
            await tx.CommitAsync(default);
            clock.Now = original;
        }

        async Task<(int Status, Guid Booking)> Attempt()
        {
            var booking = Guid.NewGuid();
            await using var db = Context();
            await using var tx = await new EfUnitOfWork(db).BeginAsync("test-booking:" + booking, default);
            try
            {
                await Service(db).ConsumeForBookingAsync(rider, quoteId, booking, route, 1, default);
                await tx.CommitAsync(default);
                return (200, booking);
            }
            catch (AppFault fault) { return (fault.Status, booking); }
        }
        var attempts = await Task.WhenAll(Attempt(), Attempt());
        Assert.Equal(new[] { 200, 409 }, attempts.Select(x => x.Status).Order().ToArray());
        await using var verify = Context();
        var consumed = await Service(verify).GetOwnedQuoteAsync(rider, quoteId, default);
        Assert.Equal(attempts.Single(x => x.Status == 200).Booking, consumed.ConsumedBookingId);
        Assert.Equal(clock.Now, consumed.ConsumedAt);
        Assert.False(consumed.CanBook(rider.Id, route.PickupId, route.DestinationId, route.ZoneId, route.CategoryId,
            1, 4, tariff, clock.Now));
    }
    private sealed class DelayGuard(Action delay) : IPricingBookingCouponGuard
    {
        public Task<CouponConsumptionReceipt?> StageAsync(AuthenticatedActor actor, FareQuote quote,
            Guid bookingId, bool requireCoupon, CancellationToken ct)
        {
            delay();
            return Task.FromResult<CouponConsumptionReceipt?>(null);
        }
    }
}
