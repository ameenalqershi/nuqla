using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;
using StoredQuote = Nuqla.Domain.Pricing.FareQuote;
using ResponseQuote = Nuqla.Contracts.V1.FareQuote;

namespace Nuqla.IntegrationTests.Pricing;

public sealed class FareQuoteCommandTests
{
    [PostgresFact]
    public async Task ConcurrentIdenticalRequestsPersistOneQuoteAndReplayWithoutProviders()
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
        var clock = new TestClock { Now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero).AddTicks(7) };
        var actor = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
            100, 200, 60, 0, 30, 15000, 1250, clock.Now.AddSeconds(-1), true);
        var request = new FareRequest(new Address(Guid.NewGuid(), "from", "from", new GeoPoint(15.3, 44.2)),
            new Address(Guid.NewGuid(), "to", "to", new GeoPoint(15.4, 44.3)), tariff.CategoryId);
        var evidence = new FareRouteEvidence(tariff.ZoneId, 1, 10000, tariff.ZoneId, 1, 10000, 1,
            15.3, 44.2, 15.4, 44.3, clock.Now);
        var facts = new VerifiedQuoteInput(new ResolvedFareContext(request.Pickup.Id, request.Destination.Id,
            tariff.ZoneId, tariff.CategoryId, 4, 1500, 90, false, evidence, clock.Now.AddSeconds(30)), "Test category", 30, 60);
        await using (var db = Context())
        {
            await DatabaseMigrator.MigrateAsync(db);
            db.Add(tariff);
            await db.SaveChangesAsync();
        }
        var calls = 0;
        var key = Guid.NewGuid().ToString("N");
        FareQuoteCommand Command(NuqlaDbContext db)
        {
            var work = new EfUnitOfWork(db);
            return new(new PricingService(new PricingRepository(db), work, clock, zoneGuard: new TestZoneCommitGuard(), fleetGuard: new TestZoneCommitGuard()), new IdempotentCommand(db, work, clock));
        }
        async Task<ResponseQuote> Execute(FareRequest payload, string token, bool fail = false)
        {
            await using var db = Context();
            return await Command(db).ExecuteAsync(actor, token, payload, _ =>
            {
                Interlocked.Increment(ref calls);
                if (fail) throw new AppFault(503, "maps_unavailable", "Test provider unavailable");
                return Task.FromResult(facts);
            }, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), default);
        }
        var responses = await Task.WhenAll(Execute(request, key), Execute(request, key));
        Assert.Equal(responses[0], responses[1]);
        Assert.Equal(1, calls);
        Assert.Equal(new Money(490, "YER"), responses[0].Amount);
        Assert.Equal(responses[0], await Execute(request, key, fail: true));
        Assert.Equal(1, calls);
        var conflict = await Assert.ThrowsAsync<AppFault>(() =>
            Execute(request with { Destination = request.Destination with { Label = "changed" } }, key));
        Assert.Equal(409, conflict.Status);
        Assert.Equal(1, calls);
        var retryKey = Guid.NewGuid().ToString("N");
        await Assert.ThrowsAsync<AppFault>(() => Execute(request, retryKey, fail: true));
        var retry = await Execute(request, retryKey);
        Assert.NotEqual(responses[0].Id, retry.Id);
        // Simulate elapsed time at the final zone fence while the trip route
        // is still fresh. The failed command must not persist a replay record.
        var original = clock.Now;
        var expiredKey = Guid.NewGuid().ToString("N");
        await using (var db = Context())
        {
            var work = new EfUnitOfWork(db);
            var service = new PricingService(new PricingRepository(db), work, clock,
                zoneGuard: new DelayedZoneGuard(() => clock.Now = original.AddSeconds(30)),
                fleetGuard: new TestZoneCommitGuard());
            var command = new FareQuoteCommand(service, new IdempotentCommand(db, work, clock));
            var expired = await Assert.ThrowsAsync<AppFault>(() => command.ExecuteAsync(actor, expiredKey,
                request, _ => Task.FromResult(facts), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), default));
            Assert.Equal(409, expired.Status);
        }
        clock.Now = original;
        await using var verify = Context();
        Assert.Equal(2, await verify.Set<StoredQuote>().CountAsync(x => x.RiderId == actor.Id));
        var persisted = await verify.Set<StoredQuote>().AsNoTracking().SingleAsync(x => x.Id == responses[0].Id);
        Assert.Equal(responses[0].ExpiresAt, persisted.ExpiresAt);
        Assert.Equal(0, persisted.IssuedAt.UtcTicks % 10);
        Assert.Equal(0, persisted.RouteEvidence!.CalculatedAt.UtcTicks % 10);
        Assert.Equal(2, await verify.IdempotencyRecords.CountAsync(x => x.ActorId == actor.Id && x.OperationId == "quoteFare"));
    }
    private sealed class DelayedZoneGuard(Action advance) : IPricingZoneCommitGuard
    {
        public Task RequireCurrentAsync(FareRouteEvidence evidence, CancellationToken ct)
        {
            advance();
            return Task.CompletedTask;
        }
    }
}
