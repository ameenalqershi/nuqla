using Microsoft.EntityFrameworkCore;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Geography;
using Nuqla.IntegrationTests.Coverage;
using Zone = Nuqla.Contracts.V1.Zone;

namespace Nuqla.IntegrationTests.Regression.Round14;

/// <summary>"A new zone starts with the prices of its city": the prices people of that city are charged today.</summary>
public sealed class ZonePriceTests
{
    private static async Task<Guid> Created(A4World w, ZoneInput input)
    {
        var answer = await w.CreateAsync(input);
        ZoneTools.Is(answer, 200);
        return w.Wire.Decode<Zone>(answer.Body).Id;
    }

    private static async Task<Guid> CategoryOf(A4World w) => (await w.PricesAsync((await w.ZoneOf(0)).Id)).Keys.Single();

    [PostgresFact]
    public Task AClosedZoneWithMorePricesIsNeverTheModel() => A4World.Run(async w =>
    {
        var category = await CategoryOf(w);
        await w.AddZoneAsync(w.Cities[0].Id, "Closed", 17.0, false, (category, 7), (Guid.NewGuid(), 8), (Guid.NewGuid(), 9));
        var prices = await w.PricesAsync(await Created(w, ZoneTools.Area(w.Cities[0].Id, "North", 16.0)));
        Assert.Equal(new Dictionary<Guid, long> { [category] = 100_000 }, prices);
    });

    /// <summary>Two open zones sell different services. The new zone offers every one of them.</summary>
    [PostgresFact]
    public Task ANewZoneOffersEveryServiceOfItsCity() => A4World.Run(async w =>
    {
        var (first, family, cargo, moto) = (await CategoryOf(w), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await w.AddZoneAsync(w.Cities[0].Id, "East", 17.0, true, (family, 300), (cargo, 400));
        await w.AddZoneAsync(w.Cities[0].Id, "West", 17.2, true, (moto, 50), (cargo, 999), (Guid.Parse("11111111-1111-1111-1111-111111111111"), 60));
        await w.AddZoneAsync(w.Cities[1].Id, "Another city", 17.4, true, (Guid.NewGuid(), 1), (Guid.NewGuid(), 2), (Guid.NewGuid(), 3), (Guid.NewGuid(), 4));
        var prices = await w.PricesAsync(await Created(w, ZoneTools.Area(w.Cities[0].Id, "North", 16.0)));
        // The zone with the most prices is the model; the others only add what it lacks.
        Assert.Equal(new Dictionary<Guid, long> { [moto] = 50, [cargo] = 999, [Guid.Parse("11111111-1111-1111-1111-111111111111")] = 60, [family] = 300, [first] = 100_000 }
            .OrderBy(p => p.Key), prices.OrderBy(p => p.Key));
    });

    /// <summary>What can never be approved is refused when it is proposed, and nobody waits three days for it.</summary>
    [PostgresTheory]
    [InlineData("future")]
    [InlineData("stopped")]
    [InlineData("replaced")]
    public Task AZoneIsNotProposedWhileItsCityHasNoCurrentPrice(string why) => A4World.Run(async w =>
    {
        var zone = await w.ZoneOf(0);
        await using (var db = w.Db())
        {
            var old = await db.Set<FareTariff>().AsNoTracking().SingleAsync(t => t.ZoneId == zone.Id);
            if (why == "future")
            {
                // The city's only price starts tomorrow.
                await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica; DELETE FROM pricing.tariff_revisions WHERE \"ZoneId\" = {0}", zone.Id);
                db.Add(ZoneTools.Price(zone.Id, old.CategoryId, 100, w.Clock.Now.AddDays(1)));
            }
            else
            {
                db.Add(ZoneTools.Price(zone.Id, old.CategoryId, 100, w.Clock.Now.AddMinutes(-1), enabled: false, id: old.Id, version: 2));
                if (why == "replaced") db.Add(ZoneTools.Price(zone.Id, old.CategoryId, 100, w.Clock.Now.AddDays(1), id: old.Id, version: 3));
            }
            await db.SaveChangesAsync();
        }
        var input = ZoneTools.Area(w.Cities[0].Id, "North", 16.0);
        ZoneTools.Is(await w.Ask(w.Near1, HttpMethod.Post, ZoneTools.Requests, new ZoneChangeRequest(input)), 409, "state_conflict");
        await using var after = w.Db();
        Assert.Equal(0, await after.Set<ChangeProposal>().CountAsync(p => p.Kind == "zone-new"));
        Assert.Equal(0, await after.Set<AuditEntry>().CountAsync(a => a.Action == "zone.propose"));
    });

    /// <summary>The price stopped between the two people: the approval fails as a whole and the proposal still waits.</summary>
    [PostgresFact]
    public Task AnApprovalWithoutACurrentPriceLeavesNothingBehind() => A4World.Run(async w =>
    {
        var input = ZoneTools.Area(w.Cities[0].Id, "North", 16.0);
        ZoneTools.Is(await w.Ask(w.Near1, HttpMethod.Post, ZoneTools.Requests, new ZoneChangeRequest(input)), 200);
        var zone = await w.ZoneOf(0); Guid category; Guid id;
        await using (var db = w.Db())
        {
            var old = await db.Set<FareTariff>().AsNoTracking().SingleAsync(t => t.ZoneId == zone.Id);
            (category, id) = (old.CategoryId, old.Id);
        }
        await w.StoreAsync(ZoneTools.Price(zone.Id, category, 100, w.Clock.Now, enabled: false, id: id, version: 2));
        ZoneTools.Is(await w.Ask(w.Near2, HttpMethod.Post, "zones", input), 409, "state_conflict");
        await using (var db = w.Db())
        {
            Assert.DoesNotContain(await w.ZonesAsync(), z => z.Name == "North");
            Assert.Equal(1, await db.Set<ChangeProposal>().CountAsync(p => p.Kind == "zone-new"));
            Assert.Equal(0, await db.Set<AuditEntry>().CountAsync(a => a.Action == "zone.create"));
        }
        await w.StoreAsync(ZoneTools.Price(zone.Id, category, 250, w.Clock.Now, id: id, version: 3));
        ZoneTools.Is(await w.Ask(w.Near2, HttpMethod.Post, "zones", input), 200);
    });

    /// <summary>A price takes effect at its own microsecond, and a later version is not copied before its time.</summary>
    [PostgresTheory]
    [InlineData(-1, 100_000)]
    [InlineData(0, 222)]
    [InlineData(1, 333)]
    public Task OnlyThePriceOfTheMomentIsCopied(int microseconds, long price) => A4World.Run(async w =>
    {
        var zone = await w.ZoneOf(0); FareTariff old; var at = w.Clock.Now.AddMinutes(1);
        await using (var db = w.Db()) old = await db.Set<FareTariff>().AsNoTracking().SingleAsync(t => t.ZoneId == zone.Id);
        await w.StoreAsync(ZoneTools.Price(zone.Id, old.CategoryId, 222, at, id: old.Id, version: 2), ZoneTools.Price(zone.Id, old.CategoryId, 333, at.AddMicroseconds(1), id: old.Id, version: 3));
        w.Clock.Now = at.AddMicroseconds(microseconds);
        Assert.Equal(price, (await w.PricesAsync(await Created(w, ZoneTools.Area(w.Cities[0].Id, "North", 16.0))))[old.CategoryId]);
    });

    /// <summary>A city whose every zone is closed can still prepare its next one.</summary>
    [PostgresFact]
    public Task ACityWithOnlyClosedZonesStillOpensANewOne() => A4World.Run(async w =>
    {
        var zone = await w.ZoneOf(0); var category = await CategoryOf(w);
        ZoneTools.Is(await w.ChangeAsync(w.Near1, w.Near2, zone, ZoneTools.Input(zone) with { Enabled = false }), 200);
        Assert.Equal(100_000, (await w.PricesAsync(await Created(w, ZoneTools.Area(w.Cities[0].Id, "North", 16.0))))[category]);
    });

    [PostgresFact]
    public Task TwoPeopleApplyingOneProposalAtOnceMakeOneZoneWithOneSetOfPrices() => A4World.Run(async w =>
    {
        var input = ZoneTools.Area(w.Cities[0].Id, "North", 16.0);
        ZoneTools.Is(await w.Ask(w.Near1, HttpMethod.Post, ZoneTools.Requests, new ZoneChangeRequest(input)), 200);
        var answers = await Task.WhenAll(new[] { w.Near2, w.Owner, w.Near2, w.Owner }.Select(p => w.Ask(p, HttpMethod.Post, "zones", input)));
        Assert.Single(answers, a => a.Status == 200);
        Assert.All(answers.Where(a => a.Status != 200), a => Assert.InRange(a.Status, 403, 409));
        await using var db = w.Db();
        var made = Assert.Single(await w.ZonesAsync(), z => z.Name == "North");
        Assert.Equal(1, await db.Set<FareTariff>().CountAsync(t => t.ZoneId == made.Id));
    });
}
