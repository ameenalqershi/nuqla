using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;
using Nuqla.IntegrationTests.Coverage;
using Nuqla.IntegrationTests.Pricing;
using StoredQuote = Nuqla.Domain.Pricing.FareQuote;

namespace Nuqla.IntegrationTests.Regression.Round11;

public sealed class PricingPersistenceBoundaryTests
{
    private static FareTariff Tariff(DateTimeOffset at) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, 100, 200, 60, 0, 30, 10000, 1250, at, true);

    private static async Task FutureRevision(A3World w, int ticks)
    {
        var now = w.Clock.Now;
        var future = Tariff(now.AddTicks(ticks));
        var old = new FareTariff(future.Id, future.ZoneId, future.CategoryId, 1, 10, 20, 0, 0, 0, 10000, 1000, now.AddDays(-1), true);
        var next = new FareTariff(future.Id, future.ZoneId, future.CategoryId, 2, 100, 200, 60, 0, 30, 10000, 1250, now.AddTicks(ticks), true);
        await using (var db = w.Db())
        {
            db.AddRange(old, next);
            var error = await Record.ExceptionAsync(() => db.SaveChangesAsync());
            // Explicit rejection before persistence is safe; check no partial writes.
            if (error is not null)
            {
                await using var check = w.Db();
                Assert.Empty(await check.Set<FareTariff>().Where(t => t.Id == next.Id).ToListAsync());
                return;
            }
        }
        await using var verify = w.Db();
        var repo = new PricingRepository(verify);
        Assert.Equal(1L, (await repo.EffectiveAsync(old.ZoneId, old.CategoryId, now, default))!.Version);
    }

    [PostgresFact] public Task FutureTariffOneTickCannotActivateEarly() => A3World.Run(w => FutureRevision(w, 1));
    [PostgresFact] public Task FutureTariffNineTicksCannotActivateEarly() => A3World.Run(w => FutureRevision(w, 9));
    [PostgresFact] public Task FutureTariffOneMicrosecondIsNotYetEffective() => A3World.Run(w => FutureRevision(w, 10));

    // Isolated pricing boundary with the established test-only fleet/zone
    // guards. This tests verified pricing, not the full production routing host.
    private static Task Issue(A3World w, bool samePoint) => IssueCore(w, samePoint);
    private static async Task IssueCore(A3World w, bool samePoint)
    {
        var tariff = Tariff(w.Clock.Now);
        await using (var db = w.Db()) { db.Add(tariff); await db.SaveChangesAsync(); }
        var actor = new AuthenticatedActor(w.Friend.Id, Guid.NewGuid(), "rider", []);
        var pickup = new Address(Guid.NewGuid(), "from", "from", new GeoPoint(15.3, 44.2));
        var destination = new Address(Guid.NewGuid(), "to", "to", new GeoPoint(samePoint ? 15.3 : 15.4, samePoint ? 44.2 : 44.3));
        var request = new FareRequest(pickup, destination);
        var evidence = new FareRouteEvidence(tariff.ZoneId, 1, 10000, tariff.ZoneId, 1, 10000, 1,
            15.3, 44.2, samePoint ? 15.3 : 15.4, samePoint ? 44.2 : 44.3, w.Clock.Now);
        var input = new VerifiedQuoteInput(new ResolvedFareContext(pickup.Id, destination.Id, tariff.ZoneId, tariff.CategoryId,
            4, 1500, 90, false, evidence, w.Clock.Now.AddSeconds(30)), "Economy", 30, 40);
        await using (var db = w.Db())
        {
            var service = new FareOptionsService(new PricingService(new PricingRepository(db), new EfUnitOfWork(db), w.Clock,
                zoneGuard: new TestZoneCommitGuard(), fleetGuard: new TestZoneCommitGuard()));
            async Task<FareOptions> Run() => await service.IssueAsync(actor, request,
                _ => Task.FromResult<IReadOnlyList<VerifiedQuoteInput>>([input]), 10,
                TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), default);
            if (samePoint) await Assert.ThrowsAsync<AppFault>(Run);
            else Assert.Single((await Run()).Quotes);
        }
        await using var verify = w.Db();
        Assert.Equal(samePoint ? 0 : 1, await verify.Set<StoredQuote>().CountAsync(q => q.RiderId == actor.Id));
    }

    [PostgresFact] public Task IdenticalVerifiedEndpointsMustNotProduceStoredQuote() => A3World.Run(w => Issue(w, true));
    [PostgresFact] public Task DifferentVerifiedEndpointsProduceOneStoredQuote() => A3World.Run(w => Issue(w, false));

}
