using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Trips;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Regression.Round14;

/// <summary>A phone number is given to whoever may have it at the moment it is given. Every request here is stopped
/// where it waits for the lock of its key, the right to the number is taken away, and the request is let go.</summary>
public sealed class TripContactAuthorityTests
{
    private const string Captain = "{\"party\":\"captain\"}", Rider = "{\"party\":\"rider\"}";
    private static string Path(Guid trip) => $"/api/v1/trips/{trip}/contact";
    private static string Lock(C2TripWorld w, string who, string key) => $"idempotency:{w.People[who].Id}:createTripContact:{key}";

    /// <summary>The answer of a request that was waiting while <paramref name="meanwhile"/> happened.</summary>
    private static async Task<(int Status, string Body)> Waited(C2TripWorld w, string who, Guid trip, string body, Func<Task> meanwhile, string? key = null)
    {
        key ??= Round14Tools.NewKey();
        await using var barrier = await Barrier.HoldAsync(w.Db(), Lock(w, who, key));
        var request = w.Send(who, "POST", Path(trip), body, key: key);
        await barrier.ReachedByAsync(request);
        await meanwhile();
        await barrier.ReleaseAsync();
        return await request;
    }

    private static async Task Refused(C2TripWorld w, (int Status, string Body) answer, params int[] statuses)
    {
        Assert.True(statuses.Contains(answer.Status), Round14Tools.Masked($"{answer.Status} {answer.Body}"));
        Assert.False(answer.Body.Contains("tel:", StringComparison.Ordinal), "A number was given.");
        Assert.Equal(0, await w.Read(db => db.Set<AuditEntry>().CountAsync(a => a.Action == "trip.contact")));
        Assert.Equal(0, await w.Read(db => db.IdempotencyRecords.CountAsync(r => r.OperationId == "createTripContact")));
    }

    [PostgresTheory]
    [InlineData("rider", Captain)]
    [InlineData("captain", Rider)]
    [InlineData("owner", Rider)]
    public async Task ATripCancelledWhileTheRequestWaitsGivesNoNumber(string who, string body)
    {
        await using var w = await C2TripWorld.CreateAsync("r14cancel");
        await Refused(w, await Waited(w, who, w.Arrived, body, () => CancelAsync(w)), 409);
    }

    [PostgresFact]
    public async Task ATripCompletedWhileTheRequestWaitsGivesNoNumber()
    {
        await using var w = await C2TripWorld.CreateAsync("r14complete");
        await Refused(w, await Waited(w, "rider", w.Started, Captain, () => EndAsync(w, w.Started)), 409);
    }

    [PostgresFact]
    public async Task ARiderNeverGetsTheNumberOfACaptainWhoWasReplacedMeanwhile()
    {
        await using var w = await C2TripWorld.CreateAsync("r14replace");
        var next = await w.FreeCaptainAsync();
        var (status, text) = await Waited(w, "rider", w.Assigned, Captain, () => w.ReplaceCaptainAsync(w.Assigned, next.Id));
        Assert.False(text.Contains(w.People["captain3"].Phone, StringComparison.Ordinal), "The number of the captain who left was given.");
        Assert.True(status == 200 && text.Contains(next.Phone, StringComparison.Ordinal), Round14Tools.Masked($"{status} {text}"));
    }

    [PostgresFact]
    public async Task ACaptainWhoWasReplacedMeanwhileNeverGetsTheRidersNumber()
    {
        await using var w = await C2TripWorld.CreateAsync("r14lost");
        var next = await w.FreeCaptainAsync();
        await Refused(w, await Waited(w, "captain3", w.Assigned, Rider, () => w.ReplaceCaptainAsync(w.Assigned, next.Id)), 404);
    }

    [PostgresFact]
    public async Task ATripThatWentBackToSearchingMeanwhileGivesNoNumber()
    {
        await using var w = await C2TripWorld.CreateAsync("r14search");
        await Refused(w, await Waited(w, "rider", w.Assigned, Captain, () => w.ReplaceCaptainAsync(w.Assigned, null)), 409);
    }

    [PostgresTheory]
    [InlineData("permission")]
    [InlineData("city")]
    [InlineData("account")]
    [InlineData("session")]
    public async Task StaffWhoLoseTheirRightMeanwhileGetNoNumberAndLeaveNoTrace(string lost)
    {
        await using var w = await C2TripWorld.CreateAsync("r14staff");
        await Refused(w, await Waited(w, "owner", w.Started, Rider, () => LoseAsync(w, "owner", lost)), 401, 403, 404);
    }

    [PostgresTheory]
    [InlineData("rider", Captain, "session")]
    [InlineData("captain2", Rider, "session")]
    [InlineData("rider", Captain, "expiry")]
    [InlineData("captain2", Rider, "expiry")]
    [InlineData("rider", Captain, "account")]
    public async Task ASessionThatEndsWhileTheRequestWaitsGivesNoNumber(string who, string body, string lost)
    {
        await using var w = await C2TripWorld.CreateAsync("r14session");
        await Refused(w, await Waited(w, who, w.Started, body, () => LoseAsync(w, who, lost)), 401);
    }

    [PostgresFact]
    public async Task TheFiveMinutesOfANewContactStartWhenItIsGivenNotWhenItWasAskedFor()
    {
        await using var w = await C2TripWorld.CreateAsync("r14fresh");
        var (status, text) = await Waited(w, "rider", w.Started, Captain, () => { w.Clock.Now = w.Clock.Now.AddMinutes(6); return Task.CompletedTask; });
        Assert.True(status == 200, text);
        Assert.Equal(w.Clock.Now.AddMinutes(5), Expiry(text));
    }

    [PostgresFact]
    public async Task AContactThatExpiresWhileItsRepeatWaitsIsNotGivenAgain()
    {
        await using var w = await C2TripWorld.CreateAsync("r14expired");
        var key = Round14Tools.NewKey();
        await w.Expect(200, "rider", "POST", Path(w.Started), Captain, key: key);
        w.Clock.Now = w.Clock.Now.AddMinutes(4);
        var (status, text) = await Waited(w, "rider", w.Started, Captain, () => { w.Clock.Now = w.Clock.Now.AddMinutes(1); return Task.CompletedTask; }, key);
        Assert.True(status == 409, Round14Tools.Masked($"{status} {text}"));
        Assert.False(text.Contains("tel:", StringComparison.Ordinal), "A number was given.");
    }

    [PostgresFact]
    public async Task ARepeatInsideTheFiveMinutesKeepsTheFirstExpiry()
    {
        await using var w = await C2TripWorld.CreateAsync("r14repeat");
        var key = Round14Tools.NewKey();
        var first = await w.Expect(200, "rider", "POST", Path(w.Started), Captain, key: key);
        w.Clock.Now = w.Clock.Now.AddMinutes(5).AddMicroseconds(-1);
        Assert.Equal(first, await w.Expect(200, "rider", "POST", Path(w.Started), Captain, key: key));
        w.Clock.Now = w.Clock.Now.AddMicroseconds(1);
        await w.Expect(409, "rider", "POST", Path(w.Started), Captain, code: "state_conflict", key: key);
    }

    /// <summary>The other order: the number is being given, and whoever takes the right away waits until that is done.
    /// The request is stopped at its last step, where it writes the audit entry.</summary>
    [PostgresTheory]
    [InlineData("account")]
    [InlineData("session")]
    [InlineData("assignment")]
    [InlineData("trip")]
    public async Task TheRightToTheNumberIsHeldUntilTheAnswerIsCommitted(string what)
    {
        await using var w = await C2TripWorld.CreateAsync("r14held");
        await using var stop = w.Db();
        await using var tx = await stop.Database.BeginTransactionAsync();
        await stop.Database.ExecuteSqlRawAsync("LOCK TABLE \"authorization\".audit_entries IN SHARE ROW EXCLUSIVE MODE");
        var request = w.Send("owner", "POST", Path(w.Started), Rider);
        for (var i = 0; !await stop.Database.SqlQueryRaw<bool>("SELECT EXISTS (SELECT 1 FROM pg_locks l JOIN pg_database d ON d.oid = l.database WHERE d.datname = current_database() AND l.locktype = 'relation' AND NOT l.granted) AS \"Value\"").SingleAsync(); i++)
        {
            Assert.True(i < 1000 && !request.IsCompleted, "The request never reached its audit entry.");
            await Task.Delay(20);
        }
        await using (var other = w.Db())
        {
            await using var change = await other.Database.BeginTransactionAsync();
            await other.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '300ms'");
            var staff = w.People["owner"].Id;
            var blocked = await Record.ExceptionAsync(() => what switch
            {
                "account" => other.Database.ExecuteSqlInterpolatedAsync($"""UPDATE identity.accounts SET "Status" = 'suspended' WHERE "Id" = {staff}"""),
                "session" => other.Database.ExecuteSqlInterpolatedAsync($"""UPDATE identity.sessions SET "RevokedAt" = now() WHERE "ActorId" = {staff}"""),
                "assignment" => other.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "authorization".staff_assignments SET "Version" = "Version" + 1 WHERE "ActorId" = {staff}"""),
                _ => other.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({TripTransaction.LockKey(w.Started)}, 0))"),
            });
            Assert.Equal("55P03", ((blocked as Npgsql.PostgresException) ?? blocked?.InnerException as Npgsql.PostgresException)?.SqlState);
        }
        await tx.RollbackAsync();
        var (status, text) = await request;
        Assert.True(status == 200, text);
        Assert.Equal(1, await w.Read(db => db.Set<AuditEntry>().CountAsync(a => a.Action == "trip.contact")));
    }

    [PostgresFact]
    public async Task OneKeySentFourTimesAtOnceByStaffOpensAndRecordsOneContact()
    {
        await using var w = await C2TripWorld.CreateAsync("r14once");
        var key = Round14Tools.NewKey();
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => w.Send("owner", "POST", Path(w.Started), Rider, key: key)));
        Assert.All(answers, a => Assert.Equal((200, answers[0].Body), a));
        Assert.Equal(1, await w.Read(db => db.Set<AuditEntry>().CountAsync(a => a.Action == "trip.contact")));
        Assert.DoesNotContain(w.People["rider"].Phone, await w.Read(db => db.IdempotencyRecords.Where(r => r.Key == key).Select(r => r.ResponseJson).SingleAsync()));
    }

    [PostgresFact]
    public async Task EverybodyEntitledStillGetsTheNumberOfTheOtherSide()
    {
        await using var w = await C2TripWorld.CreateAsync("r14ok");
        foreach (var (who, trip, body, person) in new[]
        {
            ("rider", w.Assigned, Captain, "captain3"), ("captain3", w.Assigned, Rider, "rider"), ("rider", w.Arrived, Captain, "captain"),
            ("captain2", w.Started, Rider, "rider"), ("owner", w.Started, Captain, "captain2"), ("owner", w.Started, Rider, "rider"),
        })
            Assert.Contains("\"tel:" + w.People[person].Phone.Replace("+", "\\u002B") + "\"", (await w.Expect(200, who, "POST", Path(trip), body)).Replace("tel:+", "tel:\\u002B"));
        await w.Expect(409, "rider", "POST", Path(w.Completed), Captain, code: "state_conflict");
        await w.Expect(403, "rider", "POST", Path(w.Started), Rider, code: "forbidden");
        await w.Expect(404, "rider2", "POST", Path(w.Started), Captain, code: "not_found");
    }

    /// <summary>A clock that went back changes nothing about who may have the number: the repeat still needs the trip.</summary>
    [PostgresFact]
    public async Task ARepeatUnderAClockThatWentBackStillNeedsTheTrip()
    {
        await using var w = await C2TripWorld.CreateAsync("r14back");
        var key = Round14Tools.NewKey();
        w.Clock.Now = w.Clock.Now.AddMinutes(2);
        var first = await w.Expect(200, "owner", "POST", Path(w.Started), Rider, key: key);
        w.Clock.Now = w.Clock.Now.AddMinutes(-1);
        Assert.Equal(first, await w.Expect(200, "owner", "POST", Path(w.Started), Rider, key: key));
        Assert.Equal(1, await w.Read(db => db.Set<AuditEntry>().CountAsync(a => a.Action == "trip.contact")));
        await EndAsync(w, w.Started);
        await w.Expect(409, "owner", "POST", Path(w.Started), Rider, code: "state_conflict", key: key);
    }

    private static DateTimeOffset Expiry(string json) => JsonDocument.Parse(json).RootElement.GetProperty("expiresAt").GetDateTimeOffset();

    private static async Task CancelAsync(C2TripWorld w)
    {
        var quote = await w.Expect(200, "rider", "POST", $"/api/v1/trips/{w.Arrived}/cancellation-quote", "{\"reasonCode\":\"changed\"}");
        await w.Expect(200, "rider", "POST", $"/api/v1/trips/{w.Arrived}/actions",
            "{\"action\":\"cancel\",\"reasonCode\":\"changed\",\"cancellationQuoteId\":\"" + JsonDocument.Parse(quote).RootElement.GetProperty("id").GetString() + "\"}", 3);
    }

    // The status is what a contact depends on; how a trip is measured has its own tests.
    private static Task EndAsync(C2TripWorld w, Guid trip) => w.Read(async db =>
    {
        await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(trip), default);
        var row = await db.Set<TripLifecycle>().SingleAsync(t => t.Id == trip);
        row.MarkCompleted(row.Version, row.CaptainId!.Value, new(trip, row.Version, Guid.NewGuid(), Guid.NewGuid(), 2500, 60, false, w.Clock.Now),
            await db.Set<Nuqla.Domain.Pricing.FareTariff>().SingleAsync(t => t.Id == row.TariffId), w.Clock.Now);
        await tx.CommitAsync(default);
        return 0;
    });

    private static async Task LoseAsync(C2TripWorld w, string who, string what)
    {
        var id = w.People[who].Id;
        switch (what)
        {
            case "permission": await w.Db().ChangeAsync<UserAccount>(a => a.Id == id, a => a.SetPermissions(a.Permissions.Except(["saf-01.createTripContact"]).ToArray())); break;
            case "city": await w.Db().MoveStaffAsync(id, Guid.NewGuid()); break;
            case "account": await w.Suspend(who); break;
            case "session": await w.Db().ChangeAsync<LoginSession>(s => s.ActorId == id, s => s.End(w.Clock.Now)); break;
            default: w.Clock.Now = (await w.Read(db => db.Set<LoginSession>().Where(s => s.ActorId == id).Select(s => s.AccessExpiresAt).SingleAsync())); break;
        }
    }
}
