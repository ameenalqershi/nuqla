using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Geography;
using Nuqla.Application.Trips;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Safety;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Regression.Round14;

/// <summary>Public links to a running trip: how many live, which one makes room, and what they show when the trip
/// changes hands or a person is suspended.</summary>
public sealed class TripShareLinkTests
{
    private static string Share(Guid trip) => $"/api/v1/trips/{trip}/share";

    private static string Token(string json)
    {
        var url = JsonDocument.Parse(json).RootElement.GetProperty("url").GetString()!;
        return url[(url.IndexOf('#') + 1)..];
    }

    private static async Task<string> Link(C2TripWorld w, string who, Guid trip) => Token(await w.Expect(200, who, "POST", Share(trip)));
    private static Task<(int Status, string Body)> Open(C2TripWorld w, string token) => w.Send("anon", "GET", "/api/v1/shared-trip?token=" + token);

    private static async Task<int[]> Statuses(C2TripWorld w, IEnumerable<string> tokens)
    {
        var all = new List<int>();
        foreach (var token in tokens) all.Add((await Open(w, token)).Status);
        return [.. all];
    }

    [PostgresFact]
    public async Task LinksMadeInOneInstantMakeRoomOldestFirst()
    {
        await using var w = await C2TripWorld.CreateAsync("r14tie");
        var links = new List<string>();
        for (var i = 0; i < 8; i++) links.Add(await Link(w, "rider", w.Started));
        Assert.Equal(new[] { 410, 410, 410, 200, 200, 200, 200, 200 }, await Statuses(w, links));
    }

    [PostgresFact]
    public async Task ALinkMadeAfterTheClockWentBackIsStillTheNewest()
    {
        await using var w = await C2TripWorld.CreateAsync("r14clock");
        var now = w.Clock.Now.AddMinutes(1); var links = new List<string>();
        for (var i = 0; i < 5; i++) { w.Clock.Now = now.AddSeconds(i); links.Add(await Link(w, "rider", w.Started)); }
        w.Clock.Now = now.AddSeconds(-30);
        for (var i = 0; i < 2; i++) { links.Add(await Link(w, "rider", w.Started)); w.Clock.Now = w.Clock.Now.AddSeconds(1); }
        w.Clock.Now = now.AddSeconds(10);
        Assert.Equal(new[] { 410, 410, 200, 200, 200, 200, 200 }, await Statuses(w, links));
    }

    [PostgresFact]
    public async Task TwelveLinksAskedForAtOnceLeaveExactlyFive()
    {
        await using var w = await C2TripWorld.CreateAsync("r14many");
        var links = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Link(w, "rider", w.Started)));
        Assert.Equal(12, links.Distinct().Count());
        Assert.Equal(5, (await Statuses(w, links)).Count(s => s == 200));
        Assert.Equal((12, 5), (await w.Read(db => db.Set<TripShareGrant>().CountAsync()), await w.Read(db => db.Set<TripShareGrant>().CountAsync(g => g.RevokedAt == null))));
    }

    [PostgresFact]
    public async Task TheLimitOfOnePersonNeverTakesTheLinkOfTheOther()
    {
        await using var w = await C2TripWorld.CreateAsync("r14limit");
        var theirs = await Link(w, "captain2", w.Started);
        for (var i = 0; i < 7; i++) await Link(w, "rider", w.Started);
        Assert.Equal(200, (await Open(w, theirs)).Status);
        Assert.Equal(1, await w.Read(db => db.Set<TripShareGrant>().CountAsync(g => g.RevokedAt == null && g.IssuerId == w.People["captain2"].Id)));
    }

    [PostgresFact]
    public async Task ACaptainWhoLostTheTripNoLongerSharesItAndTheRidersLinkFollowsTheNewOne()
    {
        await using var w = await C2TripWorld.CreateAsync("r14hand");
        var old = w.People["captain3"]; var next = await w.FreeCaptainAsync();
        await LocateAsync(w, old.Id, 15.31);
        var (mine, theirs) = (await Link(w, "rider", w.Assigned), await Link(w, "captain3", w.Assigned));
        Assert.Contains("15.31", (await Open(w, mine)).Body);
        w.Clock.Now = w.Clock.Now.AddSeconds(5);
        await w.ReplaceCaptainAsync(w.Assigned, null);
        Assert.Equal(new[] { 409, 410 }, await Statuses(w, [mine, theirs]));
        await w.ReplaceCaptainAsync(w.Assigned, next.Id);
        var seen = await Open(w, mine);
        Assert.True(seen.Status == 200 && !seen.Body.Contains("15.31", StringComparison.Ordinal), seen.Body);
        // A place the new captain sent before this trip was theirs is not part of it either.
        await LocateAsync(w, next.Id, 15.32, w.Clock.Now.AddSeconds(-1));
        Assert.DoesNotContain("15.32", (await Open(w, mine)).Body);
        await LocateAsync(w, next.Id, 15.33, w.Clock.Now, 2);
        Assert.Contains("15.33", (await Open(w, mine)).Body);
        Assert.Equal(410, (await Open(w, theirs)).Status);
    }

    /// <summary>The approved rule keeps a captain who was released off the same trip for good, so an old link can
    /// never find its captain on the trip again.</summary>
    [PostgresFact]
    public async Task ACaptainWhoWasReleasedCannotBeGivenTheSameTripAgain()
    {
        await using var w = await C2TripWorld.CreateAsync("r14again");
        await using var db = w.Db();
        var (trip, old) = (w.Assigned, w.People["captain3"].Id);
        Assert.True(await Nuqla.Infrastructure.Dispatch.ReassignmentOfferGuard.AllowsAsync(db, trip, 2, old, w.Clock.Now, default));
        // The history row of a release is written with offers and vehicles; only who was released matters here.
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
        await InsertReleaseAsync(db, trip, old, w.Clock.Now);
        foreach (var at in new[] { w.Clock.Now, w.Clock.Now.AddDays(1) })
            Assert.False(await Nuqla.Infrastructure.Dispatch.ReassignmentOfferGuard.AllowsAsync(db, trip, 9, old, at, default));
        Assert.True(await Nuqla.Infrastructure.Dispatch.ReassignmentOfferGuard.AllowsAsync(db, trip, 9, Guid.NewGuid(), w.Clock.Now.AddDays(1), default));
    }

    [PostgresFact]
    public async Task AShareThatWaitsForAReassignmentIsRefusedAndStoresNothing()
    {
        await using var w = await C2TripWorld.CreateAsync("r14wait");
        var next = await w.FreeCaptainAsync();
        await using var barrier = await Barrier.HoldAsync(w.Db(), TripTransaction.LockKey(w.Assigned));
        var request = w.Send("captain3", "POST", Share(w.Assigned));
        await barrier.ReachedByAsync(request);
        await w.ReplaceCaptainAsync(w.Assigned, next.Id, locked: true);
        await barrier.ReleaseAsync();
        Assert.Equal(404, (await request).Status);
        Assert.Equal(0, await w.Read(db => db.Set<TripShareGrant>().CountAsync()));
    }

    [PostgresFact]
    public async Task ALinkOpenedDuringAReassignmentShowsNothingOfTheCaptainWhoLeft()
    {
        await using var w = await C2TripWorld.CreateAsync("r14open");
        var next = await w.FreeCaptainAsync();
        await LocateAsync(w, w.People["captain3"].Id, 15.31);
        var (mine, theirs) = (await Link(w, "rider", w.Assigned), await Link(w, "captain3", w.Assigned));
        w.Clock.Now = w.Clock.Now.AddSeconds(5);
        await using var barrier = await Barrier.HoldAsync(w.Db(), TripTransaction.LockKey(w.Assigned));
        var (rider, captain) = (Open(w, mine), Open(w, theirs));
        await barrier.ReachedByAsync(Task.WhenAll(rider, captain));
        await w.ReplaceCaptainAsync(w.Assigned, next.Id, locked: true);
        await barrier.ReleaseAsync();
        Assert.DoesNotContain("15.31", (await rider).Body);
        Assert.Equal((200, 410), ((await rider).Status, (await captain).Status));
    }

    [PostgresFact]
    public async Task ALinkRevokedWhileSomebodyOpensItIsClosedForThem()
    {
        await using var w = await C2TripWorld.CreateAsync("r14revoke");
        var token = await Link(w, "rider", w.Started);
        await using var barrier = await Barrier.HoldAsync(w.Db(), TripTransaction.LockKey(w.Started));
        var revoke = w.Send("rider", "DELETE", Share(w.Started));
        await barrier.ReachedByAsync(revoke);
        var open = Open(w, token);
        await Task.Delay(200);
        await barrier.ReleaseAsync();
        Assert.Equal((204, 410), ((await revoke).Status, (await open).Status));
    }

    [PostgresFact]
    public async Task SharesAndRevokesAtOnceNeverLeaveMoreThanFiveAndTheLastRevokeEndsAll()
    {
        await using var w = await C2TripWorld.CreateAsync("r14mix");
        await Task.WhenAll(Enumerable.Range(0, 12).Select(i => w.Send("rider", i % 4 == 3 ? "DELETE" : "POST", Share(w.Started))));
        Assert.InRange(await w.Read(db => db.Set<TripShareGrant>().CountAsync(g => g.RevokedAt == null)), 0, 5);
        await w.Expect(204, "rider", "DELETE", Share(w.Started));
        Assert.Equal(0, await w.Read(db => db.Set<TripShareGrant>().CountAsync(g => g.RevokedAt == null)));
    }

    /// <summary>The approved rule refuses to suspend a person on a running trip, so a link never follows somebody
    /// who is suspended. What stays is the end of the trip, without a place, until the link expires.</summary>
    [PostgresFact]
    public async Task APersonOnARunningTripCannotBeSuspendedAndALinkShowsOnlyTheEndAfterwards()
    {
        await using var w = await C2TripWorld.CreateAsync("r14suspend");
        var token = await Link(w, "captain2", w.Started);
        await LocateAsync(w, w.People["captain2"].Id, 15.31);
        const string suspend = "{\"action\":\"suspend\",\"reasonCode\":\"misconduct\",\"notes\":\"Round 14\"}";
        async Task<(int Status, string Body)> Suspend(string kind, string who)
        {
            var id = w.People[who].Id;
            var version = Round14Tools.VersionIn(await w.Expect(200, "owner", "GET", $"/api/v1/{kind}/{id}"));
            return await w.Send("owner", "POST", $"/api/v1/{kind}/{id}/account-actions", suspend, version);
        }
        foreach (var (kind, who) in new[] { ("captains", "captain2"), ("riders", "rider") })
        {
            var refused = await Suspend(kind, who);
            Assert.True(refused.Status == 409 && refused.Body.Contains("state_conflict", StringComparison.Ordinal), refused.Body);
        }
        Assert.Contains("15.31", (await Open(w, token)).Body);
        await w.Read(async db =>
        {
            var trip = await db.Set<Nuqla.Domain.Trips.TripLifecycle>().SingleAsync(t => t.Id == w.Started);
            trip.MarkCompleted(trip.Version, trip.CaptainId!.Value, new(trip.Id, trip.Version, Guid.NewGuid(), Guid.NewGuid(), 2500, 60, false, w.Clock.Now),
                await db.Set<Nuqla.Domain.Pricing.FareTariff>().SingleAsync(t => t.Id == trip.TariffId), w.Clock.Now);
            return await db.SaveChangesAsync();
        });
        var done = await Suspend("captains", "captain2");
        Assert.True(done.Status == 200, done.Body);
        var (status, body) = await Open(w, token);
        Assert.True(status == 200 && body.Contains("\"completed\"", StringComparison.Ordinal), body);
        Assert.DoesNotContain("latitude", body);
        await w.Expect(401, "captain2", "POST", Share(w.Started));
        await w.Expect(401, "captain2", "DELETE", Share(w.Started));
        w.Clock.Now = w.Clock.Now.AddDays(1);
        Assert.Equal(410, (await Open(w, token)).Status);
    }

    private static Task LocateAsync(C2TripWorld w, Guid captain, double latitude, DateTimeOffset? at = null, long sequence = 1) => w.Read(async db =>
    {
        await using var tx = await new EfUnitOfWork(db).BeginAsync(TrackingTransaction.LockKey(captain), default);
        await new TrackingRepository(db).StoreLatestAsync(captain, new LocationObservation(new(latitude, 44.2), at ?? w.Clock.Now, 5, sequence), default);
        await tx.CommitAsync(default);
        return 0;
    });

    private static async Task InsertReleaseAsync(NuqlaDbContext db, Guid trip, Guid captain, DateTimeOffset now)
    {
        var table = db.Model.FindEntityType(typeof(Nuqla.Domain.Trips.TripAssignmentRelease))!;
        var row = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Nuqla.Domain.Trips.TripAssignmentRelease));
        var entry = db.Entry(row);
        foreach (var property in table.GetProperties())
            entry.Property(property.Name).CurrentValue = property.Name switch
            {
                "TripId" => trip, "PreviousCaptainId" => captain,
                _ when property.ClrType == typeof(Guid) => Guid.NewGuid(),
                _ when property.ClrType == typeof(DateTimeOffset) => property.Name.Contains("Expires", StringComparison.Ordinal) ? now.AddMinutes(1) : now,
                _ when property.ClrType == typeof(string) => "captain_unavailable",
                _ when property.ClrType == typeof(long) => 3L,
                _ when property.ClrType == typeof(int) => 1,
                _ => entry.Property(property.Name).CurrentValue,
            };
        entry.State = EntityState.Added;
        await db.SaveChangesAsync();
    }
}
