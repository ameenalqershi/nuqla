using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Every promotion belongs to one city. Staff of a city list, change, enable and disable only that
/// city's promotions and create them only there; staff without a city reach none; the owner reaches every city.
/// A coupon discounts only a trip whose pickup zone lies in the promotion's city. Fixture people are invented.</summary>
public sealed class B5PromotionCityTests
{
    private const string Path = "/api/v1/promotions";

    private static string Offer(string code, Guid city, bool enabled = true) =>
        $"{{\"code\":\"{code}\",\"title\":\"Test offer\",\"validFrom\":\"{DateTimeOffset.UtcNow.AddDays(-1):O}\",\"validTo\":\"{DateTimeOffset.UtcNow.AddDays(10):O}\"," +
        $"\"enabled\":{(enabled ? "true" : "false")},\"discountKind\":\"percentage\",\"eligibility\":\"all\",\"cityId\":\"{city}\",\"discountBasisPoints\":1000}}";

    private static Guid[] Cities(string page)
    {
        using var doc = JsonDocument.Parse(page);
        return doc.RootElement.TryGetProperty("cityIds", out var ids) ? ids.EnumerateArray().Select(x => x.GetGuid()).ToArray() : [];
    }

    private static Guid CityOf(string promotion)
    {
        using var doc = JsonDocument.Parse(promotion);
        return doc.RootElement.GetProperty("cityId").GetGuid();
    }

    [PostgresFact]
    public async Task Staff_of_one_city_neither_list_change_toggle_nor_create_another_citys_promotions()
    {
        await using var w = await BWorld.CreateAsync("b5promo");
        var c = await B2Cities.CreateAsync(w);
        var here = await c.Ok("ctl", "POST", Path, Offer("B5HERE", w.City));
        var there = await c.Ok("far", "POST", Path, Offer("B5THERE", w.Elsewhere));
        Guid mine = B2Cities.Id(here), theirs = B2Cities.Id(there);
        Assert.Equal(w.City, CityOf(here));
        Assert.Equal(w.Elsewhere, CityOf(there));

        // Listing: each city sees its own, the owner both, staff without a city none.
        var ctl = await c.Ok("ctl", "GET", Path + "?limit=100");
        B2Cities.Sees(ctl, [mine], [theirs], "ctl promotions");
        Assert.Equal([w.City], Cities(ctl));
        B2Cities.Sees(await c.Ok("far", "GET", Path + "?limit=100"), [theirs], [mine], "far promotions");
        var owner = await c.Ok("owner", "GET", Path + "?limit=100");
        B2Cities.Sees(owner, [mine, theirs], [], "owner promotions");
        Assert.Equal(new[] { w.City, w.Elsewhere }.Order(), Cities(owner).Order());
        var nocity = await c.Ok("nocity", "GET", Path + "?limit=100");
        B2Cities.Sees(nocity, [], [mine, theirs], "nocity promotions");
        Assert.Empty(Cities(nocity));

        // Changing, disabling and moving another city's promotion is refused and changes nothing.
        async Task<VersionedPromotion> Stored(Guid id) => await w.Read(db => db.Set<VersionedPromotion>().AsNoTracking().SingleAsync(p => p.Id == id));
        var before = await Stored(theirs);
        await c.Refused("ctl", "PUT", $"{Path}/{theirs}", Offer("B5THERE", w.Elsewhere, enabled: false), before.Version);
        await c.Refused("ctl", "PUT", $"{Path}/{theirs}", Offer("B5TAKEN", w.City), before.Version);
        await c.Refused("nocity", "PUT", $"{Path}/{theirs}", Offer("B5THERE", w.Elsewhere, enabled: false), before.Version);
        await c.Refused("nocity", "PUT", $"{Path}/{mine}", Offer("B5HERE", w.City, enabled: false), 1);
        var after = await Stored(theirs);
        Assert.Equal((before.Version, before.Enabled, before.Code, before.CityId), (after.Version, after.Enabled, after.Code, after.CityId));
        Assert.True((await Stored(mine)).Enabled);

        // Creating in, or moving into, a city the staff member does not hold.
        await w.Expect(403, "ctl", "POST", Path, Offer("B5FAR", w.Elsewhere));
        await w.Expect(403, "nocity", "POST", Path, Offer("B5NONE", w.City));
        await w.Expect(403, "ctl", "PUT", $"{Path}/{mine}", Offer("B5HERE", w.Elsewhere), 1);
        Assert.Equal(2, await w.Read(db => db.Set<VersionedPromotion>().CountAsync()));
        Assert.Equal(w.City, (await Stored(mine)).CityId);

        // The city's own staff disable and enable their offer; the owner changes both cities and moves offers.
        var off = await c.Ok("ctl", "PUT", $"{Path}/{mine}", Offer("B5HERE", w.City, enabled: false), 1);
        Assert.Equal(2, B2Cities.Version(off));
        await c.Ok("ctl", "PUT", $"{Path}/{mine}", Offer("B5HERE", w.City), 2);
        await c.Ok("owner", "PUT", $"{Path}/{theirs}", Offer("B5THERE", w.Elsewhere, enabled: false), before.Version);
        var moved = await c.Ok("owner", "PUT", $"{Path}/{theirs}", Offer("B5THERE", w.City, enabled: false), before.Version + 1);
        Assert.Equal(w.City, CityOf(moved));
        B2Cities.Sees(await c.Ok("ctl", "GET", Path + "?limit=100"), [mine, theirs], [], "ctl after the move");
        B2Cities.Sees(await c.Ok("far", "GET", Path + "?limit=100"), [], [mine, theirs], "far after the move");
        await c.Ok("owner", "POST", Path, Offer("B5OWNER", w.Elsewhere));
    }

    [PostgresFact]
    public async Task A_coupon_of_one_city_is_refused_on_a_trip_in_another_and_changes_no_fare()
    {
        await using var w = await BWorld.CreateAsync("b5coupon");
        var c = await B2Cities.CreateAsync(w);
        await c.Ok("ctl", "POST", Path, Offer("B5CITY", w.City));
        var now = DateTimeOffset.UtcNow;
        var (inCity, inOther) = (Guid.Empty, Guid.Empty);
        await using (var db = w.Db())
        {
            // An open quote of each rider: one starts in the offer's city, the other in the second city.
            FareQuote Quote(Guid rider, Guid zone, Guid tariffId)
            {
                var tariff = db.Set<FareTariff>().AsNoTracking().Single(t => t.Id == tariffId);
                var quote = FareCalculator.Issue(rider, Guid.NewGuid(), Guid.NewGuid(), zone, tariff.CategoryId, 4, 1500, 90, false, tariff, now, TimeSpan.FromMinutes(5));
                quote.BindRouteEvidence(new(zone, 1, 10_000, zone, 1, 10_000, 1, 15.35, 44.2, 15.4, 44.3, now));
                return quote;
            }
            var a = Quote(c.Rider1, w.Zone, c.Tariff1); var b = Quote(c.Rider2, c.Zone2, c.Tariff2);
            db.AddRange(a, b);
            await db.SaveChangesAsync();
            (inCity, inOther) = (a.Id, b.Id);
        }
        async Task<(long Amount, int Bindings, int Redemptions)> Fares(Guid quote) => await w.Read(async db => (
            (await db.Set<FareQuote>().AsNoTracking().SingleAsync(q => q.Id == quote)).AmountMinorUnits,
            await db.Set<QuotedCoupon>().CountAsync(), await db.Set<CouponRedemption>().CountAsync()));
        var before = await Fares(inOther);

        // The check with the quote of the other city: the existing ineligible answer, no discount.
        var (status, body) = await w.Send("rider2", "POST", "/api/v1/coupons/check", $"{{\"code\":\"B5CITY\",\"quoteId\":\"{inOther}\"}}");
        Assert.Equal(200, status);
        using (var refused = JsonDocument.Parse(body))
        {
            Assert.False(refused.RootElement.GetProperty("eligible").GetBoolean());
            Assert.Equal("coupon_ineligible", refused.RootElement.GetProperty("reasonCode").GetString());
            Assert.False(refused.RootElement.TryGetProperty("discount", out _));
        }
        // In its own city the same code discounts the fare.
        (status, body) = await w.Send("rider", "POST", "/api/v1/coupons/check", $"{{\"code\":\"B5CITY\",\"quoteId\":\"{inCity}\"}}");
        Assert.Equal(200, status);
        using (var accepted = JsonDocument.Parse(body))
        {
            Assert.True(accepted.RootElement.GetProperty("eligible").GetBoolean(), body);
            Assert.True(accepted.RootElement.GetProperty("discount").GetProperty("minorUnits").GetInt64() > 0);
        }

        // Quoting or booking with the coupon in the other city is refused and binds nothing; in the city it binds.
        await using (var scope = w.Factory.Services.CreateAsyncScope())
        {
            var sp = scope.ServiceProvider; var db = sp.GetRequiredService<NuqlaDbContext>();
            static AuthenticatedActor Actor(Guid rider) => new(rider, Guid.NewGuid(), "rider", []);
            async Task<QuotedCoupon> Bind(Guid rider, Guid quoteId)
            {
                await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync(PricingService.TariffLock, default);
                var q = await db.Set<FareQuote>().AsNoTracking().SingleAsync(x => x.Id == quoteId);
                return await sp.GetRequiredService<PersistedCouponBookingParticipant>().BindForIssueAsync(Actor(rider),
                    new TrustedCouponQuote(q.Id, q.RiderId, q.AmountMinorUnits, q.Currency, q.ExpiresAt, q.ZoneId), "B5CITY", default);
            }
            var fault = await Assert.ThrowsAsync<AppFault>(() => Bind(c.Rider2, inOther));
            Assert.Equal(409, fault.Status);
            Assert.True((await Bind(c.Rider1, inCity)).DiscountMinor > 0); // rolled back with its transaction
        }
        Assert.Equal(before, await Fares(inOther));
        Assert.Equal((0, 0), ((await Fares(inCity)).Bindings, (await Fares(inCity)).Redemptions));
    }

    /// <summary>Existing offers applied in every city. The migration narrows each one to a single city and never
    /// widens it: with one city the offer keeps its state; with several it is disabled in the first city.</summary>
    [PostgresFact]
    public async Task Migration_places_existing_offers_in_one_city_and_disables_them_when_the_city_is_a_guess()
    {
        const string before = "20261217182802_PersonalOfferStorage";
        async Task<List<(Guid Id, Guid City, bool Enabled, long Version)>> Upgrade(params (Guid City, bool Enabled)[] zones)
        {
            var raw = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
            Assert.EndsWith("_test", raw.Database ?? "", StringComparison.Ordinal);
            raw.Database = "nuqla_b5_migration_" + Guid.NewGuid().ToString("N")[..12] + "_test";
            var options = new DbContextOptionsBuilder<NuqlaDbContext>();
            NuqlaDbContext.Configure(options, raw.ConnectionString);
            await using var db = new NuqlaDbContext(options.Options);
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            try
            {
                await db.GetService<IMigrator>().MigrateAsync(before);
                foreach (var (city, enabled) in zones)
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO geography.service_zones ("Id","CityId","Name","PolygonJson","Enabled","PriceMultiplierBasisPoints","Version")
                        VALUES ({Guid.NewGuid()},{city},'Zone','[[15,44],[15,45],[16,45]]'::jsonb,{enabled},10000,1)
                        """);
                foreach (var (code, enabled) in new[] { ("B5ON", true), ("B5OFF", false) })
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO promotions.catalog ("Id","Code","Title","ValidFrom","ValidTo","Enabled","Kind","Eligibility","BasisPoints","Version")
                        VALUES ({Guid.NewGuid()},{code},'Offer',{DateTimeOffset.UtcNow.AddDays(-1)},{DateTimeOffset.UtcNow.AddDays(1)},{enabled},'Percentage','All',1000,1)
                        """);
                await DatabaseMigrator.MigrateAsync(db);
                return (await db.Set<VersionedPromotion>().AsNoTracking().OrderBy(p => p.Code).ToListAsync())
                    .Select(p => (p.Id, p.CityId, p.Enabled, p.Version)).ToList();
            }
            finally { await db.Database.EnsureDeletedAsync(); }
        }

        // One city: the offers apply exactly where they did, unchanged.
        var only = Guid.NewGuid();
        var one = await Upgrade((only, true), (only, false));
        Assert.Equal([(only, false, 1L), (only, true, 1L)], one.Select(p => (p.City, p.Enabled, p.Version)));

        // Several cities: the first with an enabled zone, every offer disabled with a new version.
        Guid low = new("10000000-0000-4000-8000-000000000000"), high = new("20000000-0000-4000-8000-000000000000");
        var several = await Upgrade((low, false), (high, true));
        Assert.Equal([(high, false, 2L), (high, false, 2L)], several.Select(p => (p.City, p.Enabled, p.Version)));

        // No zone at all: no trip could use them; disabled in a city id that matches none.
        var none = await Upgrade();
        var unassigned = Guid.Parse(Nuqla.Infrastructure.Persistence.Migrations.PromotionCity.UnassignedCity);
        Assert.Equal([(unassigned, false, 2L), (unassigned, false, 2L)], none.Select(p => (p.City, p.Enabled, p.Version)));
    }
}
