using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Pricing;

public sealed class PricingPrecisionTests
{
    [PostgresFact]
    public Task ANewTariffWaitsForItsTimeAndOneSpotIsNeverPriced() => A3World.Run(async w =>
    {
        var now = w.Clock.Now;
        Guid id = Guid.NewGuid(), zone = Guid.NewGuid(), category = Guid.NewGuid();
        FareTariff Tariff(long version, long fare, DateTimeOffset from) => new(id, zone, category, version, fare, 200, 60, 0, 30, 10000, 1250, from, true);
        await using (var db = w.Db())
        {
            db.AddRange(Tariff(1, 100, now.AddDays(-1)), Tariff(2, 900, now.AddTicks(1)));
            await db.SaveChangesAsync();
        }
        await using (var db = w.Db())
        {
            var repository = new PricingRepository(db);
            Assert.Equal(1L, (await repository.EffectiveAsync(zone, category, now, default))!.Version);
            Assert.Equal(2L, (await repository.EffectiveAsync(zone, category, now.AddTicks(10), default))!.Version);
        }

        var rider = new AuthenticatedActor(w.Rider.Id, Guid.NewGuid(), "rider", []);
        async Task<FareQuote> Issue(double latitude, double longitude)
        {
            await using var db = w.Db();
            var service = new PricingService(new PricingRepository(db), new EfUnitOfWork(db), w.Clock,
                zoneGuard: new TestZoneCommitGuard(), fleetGuard: new TestZoneCommitGuard());
            return await service.IssueVerifiedAsync(rider, new(Guid.NewGuid(), Guid.NewGuid(), zone, category, 4, 1500, 90, false,
                new(zone, 1, 10000, zone, 1, 10000, 1, 15.3, 44.2, latitude, longitude, now)), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), default);
        }
        var refused = await Assert.ThrowsAsync<AppFault>(() => Issue(15.3, 44.2));
        Assert.Equal((409, "state_conflict"), (refused.Status, refused.Code));
        var quote = await Issue(15.4, 44.3);
        await using var check = w.Db();
        Assert.Equal(quote.Id, (await check.Set<FareQuote>().SingleAsync(q => q.ZoneId == zone)).Id);
    });
}
