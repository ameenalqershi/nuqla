using Microsoft.EntityFrameworkCore;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.IntegrationTests.Coverage;
using Zone = Nuqla.Contracts.V1.Zone;

namespace Nuqla.IntegrationTests.Regression.Round14;

/// <summary>Zones of two cities with their prices and trips, asked for and applied by two people over HTTP.</summary>
internal static class ZoneTools
{
    public const string Requests = "zones/approval-requests";

    public static ZoneInput Area(Guid city, string name, double south, bool enabled = true) =>
        new(name, [new(south, 44.0), new(south, 44.05), new(south + 0.05, 44.05), new(south + 0.05, 44.0)], enabled, city, 10_000);

    public static ZoneInput Input(ServiceZone zone) =>
        new(zone.Name, zone.Polygon.Select(p => new GeoPoint(p.Latitude, p.Longitude)).ToArray(), zone.Enabled, zone.CityId, zone.PriceMultiplierBasisPoints);

    /// <summary>Every zone as it is stored now, by name.</summary>
    public static async Task<IReadOnlyList<ServiceZone>> ZonesAsync(this A4World w)
    {
        await using var db = w.Db();
        return [.. (await new ZoneRepository(db).ListAsync(null, null, 100, default)).OrderBy(z => z.Name, StringComparer.Ordinal)];
    }

    /// <summary>The zone the world gives a city.</summary>
    public static async Task<ServiceZone> ZoneOf(this A4World w, int city) => (await w.ZonesAsync()).First(z => z.CityId == w.Cities[city].Id);

    /// <summary>A zone already in use, with these prices by category.</summary>
    public static async Task<ServiceZone> AddZoneAsync(this A4World w, Guid city, string name, double south, bool enabled, params (Guid Category, long Base)[] prices)
    {
        var input = Area(city, name, south, enabled);
        var zone = new ServiceZone(Guid.NewGuid(), city, name, input.Polygon.Select(p => new GeoCoordinate(p.Latitude, p.Longitude)), enabled, 10_000, 1);
        await using var db = w.Db();
        await using var work = await new EfUnitOfWork(db).BeginAsync("round-14-zone", default);
        new ZoneRepository(db).Add(zone);
        db.AddRange(prices.Select(p => Price(zone.Id, p.Category, p.Base, w.Clock.Now.AddHours(-1))));
        await work.CommitAsync(default);
        return zone;
    }

    public static FareTariff Price(Guid zone, Guid category, long price, DateTimeOffset from, bool enabled = true, Guid? id = null, long version = 1) =>
        new(id ?? Guid.NewGuid(), zone, category, version, price, 0, 0, 0, 0, 10_000, 1000, from, enabled);

    public static async Task StoreAsync(this A4World w, params object[] rows)
    {
        await using var db = w.Db();
        db.AddRange(rows); await db.SaveChangesAsync();
    }

    /// <summary>The current prices of a zone by category.</summary>
    public static async Task<Dictionary<Guid, long>> PricesAsync(this A4World w, Guid zone)
    {
        await using var db = w.Db();
        return await db.Set<FareTariff>().AsNoTracking().Where(t => t.ZoneId == zone).ToDictionaryAsync(t => t.CategoryId, t => t.BaseFare);
    }

    public static async Task<(int Status, string Body)> CreateAsync(this A4World w, ZoneInput input)
    {
        var asked = await w.Ask(w.Near1, HttpMethod.Post, Requests, new ZoneChangeRequest(input));
        return asked.Status is 200 or 201 ? await w.Ask(w.Near2, HttpMethod.Post, "zones", input) : asked;
    }

    public static async Task<(int Status, string Body)> ChangeAsync(this A4World w, UserAccount by, UserAccount second, ServiceZone zone, ZoneInput input)
    {
        var asked = await w.Ask(by, HttpMethod.Post, Requests, new ZoneChangeRequest(input, zone.Id, zone.Version));
        return asked.Status is 200 or 201 ? await w.Ask(second, HttpMethod.Put, "zones/" + zone.Id, input, zone.Version) : asked;
    }

    public static void Is((int Status, string Body) answer, int status, string? code = null) =>
        Assert.True(answer.Status == status && (code is null || answer.Body.Contains(code, StringComparison.Ordinal)), $"expected {status} {code}, got {answer.Status} {answer.Body}");

    /// <summary>A trip of this zone at the given state, with the captain of the first city.</summary>
    public static async Task<Guid> AddTripAsync(this A4World w, ServiceZone zone, TripLifecycleStatus status)
    {
        var (rider, captain, at, trip) = (w.Cities[0].Rider.Id, w.Cities[0].Captain.Id, w.Clock.Now, Guid.NewGuid());
        await using var db = w.Db();
        var price = await db.Set<FareTariff>().FirstAsync(t => t.ZoneId == zone.Id);
        var (lat, lng) = (zone.Polygon.Average(p => p.Latitude), zone.Polygon.Average(p => p.Longitude));
        var quote = FareCalculator.Issue(rider, Guid.NewGuid(), Guid.NewGuid(), zone.Id, price.CategoryId, 4, 1500, 90, false, price, at, TimeSpan.FromMinutes(5));
        quote.BindRouteEvidence(new(zone.Id, zone.Version, 10_000, zone.Id, zone.Version, 10_000, 1, lat, lng, lat + 0.01, lng + 0.01, at));
        db.Add(new FareQuotePresentation(quote, new(new(quote.PickupId, "Pickup", "Pickup", lat, lng), new(quote.DestinationId, "Destination", "Destination", lat + 0.01, lng + 0.01), "اقتصادي", 35, 60)));
        quote.MarkConsumed(trip, at.AddSeconds(1));
        var row = TripLifecycle.CreateSearching(trip, rider, Nuqla.Domain.Payments.InitialCashPolicy.MethodId, quote);
        if (status != TripLifecycleStatus.Searching) row.Assign(1, captain, Guid.NewGuid(), at.AddSeconds(2));
        if (status == TripLifecycleStatus.Arriving) row.MarkArriving(2, captain, at.AddSeconds(3));
        if (status is TripLifecycleStatus.Arrived or TripLifecycleStatus.InProgress) row.MarkArrived(2, captain, at.AddSeconds(3));
        if (status == TripLifecycleStatus.InProgress) row.MarkStarted(3, captain, at.AddSeconds(4));
        db.AddRange(quote, row); await db.SaveChangesAsync();
        return trip;
    }
}

public sealed class ZoneChangeTests
{
    /// <summary>Who sees a trip, its money and its reports follows the city of its zone. The owner of the project
    /// decided that a zone with any trip stays in its city; a new zone is made in the other one instead.</summary>
    [PostgresFact]
    public Task AZoneWithTripsNeverMovesToAnotherCity() => A4World.Run(async w =>
    {
        var zone = await w.ZoneOf(1);
        await w.Db().MoveStaffAsync(w.Far1.Id, null); // Only two people of both cities could move a zone between them.
        ZoneTools.Is(await w.ChangeAsync(w.Owner, w.Far1, zone, ZoneTools.Input(zone) with { CityId = w.Cities[0].Id }), 409, "state_conflict");
        await using var db = w.Db();
        Assert.Equal(w.Cities[1].Id, (await w.ZonesAsync()).Single(z => z.Id == zone.Id).CityId);
        Assert.Equal(0, await db.Set<ChangeProposal>().CountAsync(p => p.Kind == "zone"));
        // Nothing of the far city became visible to the near one.
        foreach (var path in new[] { $"payments/{w.Cities[1].Fare}", $"settlements/{w.Cities[1].Settlement}", $"withdrawals/{w.Cities[1].Withdrawal}" }) await w.Hidden(w.Near1, path);
    });

    [PostgresFact]
    public Task AMoveProposedBeforeTheFirstTripIsRefusedOnceTheZoneHasOne() => A4World.Run(async w =>
    {
        var zone = await w.AddZoneAsync(w.Cities[0].Id, "New quarter", 16.0, true, (Guid.NewGuid(), 500));
        var moved = ZoneTools.Input(zone) with { CityId = w.Cities[1].Id };
        ZoneTools.Is(await w.Ask(w.Owner, HttpMethod.Post, ZoneTools.Requests, new ZoneChangeRequest(moved, zone.Id, 1)), 200);
        await w.AddTripAsync(zone, TripLifecycleStatus.InProgress);
        await w.Db().MoveStaffAsync(w.Near2.Id, null);
        ZoneTools.Is(await w.Ask(w.Near2, HttpMethod.Put, "zones/" + zone.Id, moved, 1), 409, "state_conflict");
        await using var db = w.Db();
        Assert.Equal((w.Cities[0].Id, 1L), (await w.ZonesAsync()).Where(z => z.Id == zone.Id).Select(z => (z.CityId, z.Version)).Single());
        Assert.Equal(0, await db.Set<AuditEntry>().CountAsync(a => a.Action == "zone.update"));
    });

    [PostgresFact]
    public Task AZoneWithoutTripsStillMovesAndKeepsItsPrices() => A4World.Run(async w =>
    {
        var category = Guid.NewGuid();
        var zone = await w.AddZoneAsync(w.Cities[0].Id, "New quarter", 16.0, true, (category, 500));
        await w.Db().MoveStaffAsync(w.Near2.Id, null);
        ZoneTools.Is(await w.ChangeAsync(w.Owner, w.Near2, zone, ZoneTools.Input(zone) with { CityId = w.Cities[1].Id }), 200);
        Assert.Equal(500, (await w.PricesAsync(zone.Id))[category]);
        Assert.Equal(w.Cities[1].Id, (await w.ZonesAsync()).Single(z => z.Id == zone.Id).CityId);
    });

    /// <summary>The rule in the code reads "before the trip starts": a captain at the door is still before it.</summary>
    [PostgresTheory]
    [InlineData(TripLifecycleStatus.Searching)]
    [InlineData(TripLifecycleStatus.Assigned)]
    [InlineData(TripLifecycleStatus.Arriving)]
    [InlineData(TripLifecycleStatus.Arrived)]
    public Task AZoneIsNeitherClosedNorReshapedWhileATripHasNotStarted(TripLifecycleStatus status) => A4World.Run(async w =>
    {
        var zone = await w.AddZoneAsync(w.Cities[0].Id, "New quarter", 16.0, true, (Guid.NewGuid(), 500));
        await w.AddTripAsync(zone, status);
        var input = ZoneTools.Input(zone);
        ZoneTools.Is(await w.ChangeAsync(w.Near1, w.Near2, zone, input with { Enabled = false }), 409, "state_conflict");
        ZoneTools.Is(await w.ChangeAsync(w.Near1, w.Near2, zone, input with { Polygon = ZoneTools.Area(input.CityId, "x", 16.2).Polygon }), 409, "state_conflict");
        // A new name moves nobody's pickup.
        ZoneTools.Is(await w.ChangeAsync(w.Near1, w.Near2, zone, input with { Name = "Renamed" }), 200);
    });

    [PostgresFact]
    public Task AClosureProposedEarlierIsRefusedOnceTheCaptainHasArrivedAndAllowedOnceTheTripStarts() => A4World.Run(async w =>
    {
        var zone = await w.AddZoneAsync(w.Cities[0].Id, "New quarter", 16.0, true, (Guid.NewGuid(), 500));
        var closed = ZoneTools.Input(zone) with { Enabled = false };
        ZoneTools.Is(await w.Ask(w.Near1, HttpMethod.Post, ZoneTools.Requests, new ZoneChangeRequest(closed, zone.Id, 1)), 200);
        var trip = await w.AddTripAsync(zone, TripLifecycleStatus.Arrived);
        ZoneTools.Is(await w.Ask(w.Near2, HttpMethod.Put, "zones/" + zone.Id, closed, 1), 409, "state_conflict");
        await w.Db().ChangeAsync<TripLifecycle>(t => t.Id == trip, t => t.MarkStarted(t.Version, t.CaptainId!.Value, w.Clock.Now.AddMinutes(1)));
        ZoneTools.Is(await w.Ask(w.Near2, HttpMethod.Put, "zones/" + zone.Id, closed, 1), 200);
        // The running trip keeps the price it was agreed at and ends as usual.
        await using var db = w.Db();
        var row = await db.Set<TripLifecycle>().SingleAsync(t => t.Id == trip);
        row.MarkCompleted(row.Version, row.CaptainId!.Value, new(trip, row.Version, Guid.NewGuid(), Guid.NewGuid(), 2500, 60, false, w.Clock.Now.AddMinutes(5)),
            await db.Set<FareTariff>().SingleAsync(t => t.Id == row.TariffId), w.Clock.Now.AddMinutes(5));
        await db.SaveChangesAsync();
        Assert.Equal(TripLifecycleStatus.Completed, row.Status);
    });

    /// <summary>A server clock that went back: nobody can approve a change that is not proposed yet, so it is not listed.</summary>
    [PostgresFact]
    public Task AProposalIsNotListedBeforeTheInstantItWasMade() => A4World.Run(async w =>
    {
        var made = w.Clock.Now = w.Clock.Now.AddMinutes(10);
        var input = ZoneTools.Area(w.Cities[0].Id, "North", 16.0);
        ZoneTools.Is(await w.Ask(w.Near1, HttpMethod.Post, ZoneTools.Requests, new ZoneChangeRequest(input)), 200);
        Assert.Single((await w.Get<ZoneProposalPage>(w.Near2, ZoneTools.Requests)).Items);
        w.Clock.Now = made.AddMinutes(-5);
        Assert.Empty((await w.Get<ZoneProposalPage>(w.Near2, ZoneTools.Requests)).Items);
        ZoneTools.Is(await w.Ask(w.Near2, HttpMethod.Post, "zones", input), 403);
        w.Clock.Now = made;
        Assert.Single((await w.Get<ZoneProposalPage>(w.Near2, ZoneTools.Requests)).Items);
        ZoneTools.Is(await w.Ask(w.Near2, HttpMethod.Post, "zones", input), 200);
        Assert.Empty((await w.Get<ZoneProposalPage>(w.Near2, ZoneTools.Requests)).Items);
    });

    /// <summary>A cursor is the last id the reader saw. The empty one is nobody's, and every list refuses it.</summary>
    [PostgresTheory]
    [InlineData("")]
    [InlineData("00000000000000000000000000000000")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("zz")]
    public Task ACursorThatIsNotAnIdIsRefused(string cursor) => A4World.Run(async w =>
        ZoneTools.Is(await w.Ask(w.Near1, HttpMethod.Get, ZoneTools.Requests + "?cursor=" + cursor), 400, "validation_failed"));

    [PostgresFact]
    public Task PagesNeverRepeatNorSkipNorShowAnotherCity() => A4World.Run(async w =>
    {
        for (var i = 0; i < 5; i++) ZoneTools.Is(await w.Ask(w.Near1, HttpMethod.Post, ZoneTools.Requests, new ZoneChangeRequest(ZoneTools.Area(w.Cities[0].Id, "Near " + i, 16.0 + i * 0.1))), 200);
        for (var i = 0; i < 3; i++) ZoneTools.Is(await w.Ask(w.Far1, HttpMethod.Post, ZoneTools.Requests, new ZoneChangeRequest(ZoneTools.Area(w.Cities[1].Id, "Far " + i, 17.0 + i * 0.1))), 200);
        async Task<List<ZoneProposal>> All(UserAccount who, string? start = null)
        {
            var (seen, cursor) = (new List<ZoneProposal>(), start);
            do
            {
                var page = await w.Get<ZoneProposalPage>(who, ZoneTools.Requests + "?limit=2" + (cursor is null ? "" : "&cursor=" + cursor));
                seen.AddRange(page.Items); cursor = page.NextCursor;
            } while (cursor is not null && seen.Count < 20);
            return seen;
        }
        var (near, far) = (await All(w.Near2), await All(w.Far2));
        Assert.Equal((5, 5, 3, 3), (near.Count, near.Select(p => p.Id).Distinct().Count(), far.Count, far.Select(p => p.Id).Distinct().Count()));
        Assert.All(near, p => Assert.Equal(w.Cities[0].Id, p.Input.CityId));
        Assert.Equal(8, (await All(w.Owner)).Count);
        // The id of another city, or of nobody, is only a place in the order: it shows nothing of its own and hides nothing else.
        foreach (var id in new[] { far[1].Id, Guid.NewGuid() })
            Assert.Equal(near.Where(p => p.Id.CompareTo(id) > 0).Select(p => p.Id), (await All(w.Near2, id.ToString("N"))).Select(p => p.Id));
        // An expired place in the order goes on working too.
        w.Clock.Now = w.Clock.Now.AddDays(3);
        await using (var db = w.Db())
            foreach (var person in new[] { w.Near1, w.Near2 })
                await db.Set<LoginSession>().Where(s => s.ActorId == person.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.AccessExpiresAt, w.Clock.Now.AddHours(1)).SetProperty(x => x.RefreshExpiresAt, w.Clock.Now.AddHours(1)));
        Assert.Empty(await All(w.Near2, near[0].Id.ToString("N")));
    });
}
