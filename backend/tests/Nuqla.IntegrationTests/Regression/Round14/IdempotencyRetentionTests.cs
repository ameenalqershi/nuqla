using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Profiles;
using Nuqla.IntegrationTests.Coverage;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.IntegrationTests.Regression.Round14;

/// <summary>What the owner of the project decided for stored replies: an answer is given again for thirty days, then it
/// is erased, and its key stays for ever so that the same request is refused and never done twice.</summary>
public sealed class IdempotencyRetentionTests
{
    /// <summary>The cleaner, found by name so that these tests also build on a version that has none.</summary>
    private static async Task<int> CleanAsync(NuqlaDbContext db, TimeProvider clock)
    {
        var type = Type.GetType("Nuqla.Infrastructure.Persistence.IdempotencyRetention, Nuqla.Infrastructure");
        Assert.True(type is not null, "Nothing erases expired replies.");
        return await (Task<int>)type.GetMethod("EraseExpiredAsync")!.Invoke(Activator.CreateInstance(type, db, clock), [default(CancellationToken)])!;
    }

    /// <summary>Moves one stored reply into the past by this much.</summary>
    private static async Task AgeAsync(NuqlaDbContext context, string key, TimeSpan by)
    {
        await using var db = context;
        Assert.Equal(1, await db.IdempotencyRecords.Where(r => r.Key == key).ExecuteUpdateAsync(r => r.SetProperty(x => x.CreatedAt, x => x.CreatedAt - by).SetProperty(x => x.ExpiresAt, x => x.ExpiresAt - by)));
    }

    /// <summary>A record as it stays after its reply was erased.</summary>
    private static async Task BlankAsync(Func<NuqlaDbContext> context, string key)
    {
        await AgeAsync(context(), key, TimeSpan.FromDays(30));
        await using var db = context();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE foundation.idempotency_records SET response_json = 'null' WHERE request_key = {key}");
    }

    /// <summary>The fingerprint a command keeps of its request.</summary>
    private static string Hash(object request) => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request, ContractJson.CreateOptions())));

    private static void Expired((int Status, string Body) answer) =>
        Assert.True(answer.Status == 409 && answer.Body.Contains("state_conflict", StringComparison.Ordinal), Round14Tools.Masked($"expected 409 state_conflict, got {answer.Status} {answer.Body}"));

    [PostgresFact]
    public Task MoneyIsNeverMovedTwiceByAnOldKeyAndItsAnswerEndsAfterThirtyDays() => A4World.Run(async w =>
    {
        var (near, key) = (w.Cities[0], Round14Tools.NewKey());
        Task<(int Status, string Body)> Approve() => w.Ask(w.Near2, HttpMethod.Post, $"refunds/{near.Refund}/decision", new Decision("approve"), 1, key);
        var before = await w.Balance(near.Rider);
        Assert.Equal(200, (await Approve()).Status);
        Assert.Equal(before + 300, await w.Balance(near.Rider));
        await AgeAsync(w.Db(), key, TimeSpan.FromDays(30) - TimeSpan.FromMicroseconds(1));
        Assert.Equal(200, (await Approve()).Status);
        await AgeAsync(w.Db(), key, TimeSpan.FromMicroseconds(1));
        Expired(await Approve());
        await using (var db = w.Db()) await CleanAsync(db, w.Clock);
        Expired(await Approve());
        // A clock that went back does not bring an erased answer back, and never runs the request again.
        w.Clock.Now = w.Clock.Now.AddMinutes(-1);
        Assert.Equal(409, (await Approve()).Status);
        w.Clock.Now = w.Clock.Now.AddMinutes(1);
        Assert.Equal(before + 300, await w.Balance(near.Rider));
        await w.Balanced();
    });

    [PostgresFact]
    public Task ANewRequestUnderAnExpiredKeyIsRefusedAndANewKeyWorks() => A4World.Run(async w =>
    {
        var (near, key) = (w.Cities[0], Round14Tools.NewKey());
        Task<(int Status, string Body)> Ask(long rials, string with) => w.Ask(w.Near1, HttpMethod.Post, "refunds", new RefundRequest(near.Fare, new(rials * 100, "YER"), "wrong_amount", "original"), key: with);
        Assert.Equal(200, (await Ask(100, key)).Status);
        await BlankAsync(w.Db, key);
        Expired(await Ask(100, key));
        Assert.Contains("idempotency_conflict", (await Ask(101, key)).Body);
        Assert.Equal(200, (await Ask(100, Round14Tools.NewKey())).Status);
        await using var db = w.Db();
        Assert.Equal(3, await db.Set<Nuqla.Domain.Payments.RefundRequest>().CountAsync(r => r.PaymentId == near.Fare));
    });

    /// <summary>The commands of a trip keep their own replay code. An erased reply is a refusal there too, not a failure.</summary>
    [PostgresTheory]
    [InlineData("arrive")]
    [InlineData("cancel")]
    [InlineData("contact")]
    [InlineData("book")]
    public async Task AnErasedReplyOfATripCommandIsRefused(string command)
    {
        await using var w = await C2TripWorld.CreateAsync("r14old" + command[0]);
        var key = Round14Tools.NewKey(); Func<Task<(int Status, string Body)>> send;
        if (command == "arrive")
        {
            await StoredAsync("captain3", "trip.cancel.internal.v1", Hash(new { tripId = w.Assigned, version = 2L, request = new TripAction("arrive") }));
            send = () => w.Send("captain3", "POST", $"/api/v1/trips/{w.Assigned}/actions", "{\"action\":\"arrive\"}", 2, key);
        }
        else if (command == "contact") send = () => w.Send("rider", "POST", $"/api/v1/trips/{w.Started}/contact", "{\"party\":\"captain\"}", key: key);
        else if (command == "cancel")
        {
            var quote = await w.Expect(200, "rider", "POST", $"/api/v1/trips/{w.Arrived}/cancellation-quote", "{\"reasonCode\":\"changed\"}");
            var body = "{\"action\":\"cancel\",\"reasonCode\":\"changed\",\"cancellationQuoteId\":\"" + JsonDocument.Parse(quote).RootElement.GetProperty("id").GetString() + "\"}";
            send = () => w.Send("rider", "POST", $"/api/v1/trips/{w.Arrived}/actions", body, 3, key);
        }
        else
        {
            var place = new Address(Guid.NewGuid(), "Hadda", "Hadda street", new(15.3, 44.2));
            var request = new BookingRequest(Guid.NewGuid(), InitialCashPolicy.MethodId, place, place);
            await StoredAsync("rider", "bookTrip", Hash(request));
            send = () => w.Send("rider", "POST", "/api/v1/trips", JsonSerializer.Serialize(request, ContractJson.CreateOptions()), key: key);
        }
        if (command is "contact" or "cancel")
        {
            var first = await send();
            Assert.True(first.Status == 200, Round14Tools.Masked(first.Body));
        }
        var trips = await w.Read(db => db.Set<Nuqla.Domain.Trips.TripLifecycle>().AsNoTracking().OrderBy(t => t.Id).Select(t => new { t.Id, t.Version, t.Status }).ToListAsync());
        await BlankAsync(w.Db, key);
        Expired(await send());
        Assert.Equal(trips, await w.Read(db => db.Set<Nuqla.Domain.Trips.TripLifecycle>().AsNoTracking().OrderBy(t => t.Id).Select(t => new { t.Id, t.Version, t.Status }).ToListAsync()));

        // Only the stored reply matters here; how a trip is booked or reached has its own tests.
        Task<int> StoredAsync(string who, string operation, string hash) => w.Read(db =>
        {
            db.Add(new IdempotencyRecord(w.People[who].Id, operation, key, hash, 200, "{}", w.Clock.Now, w.Clock.Now.AddDays(30)));
            return db.SaveChangesAsync();
        });
    }

    [PostgresFact]
    public Task AnErasedReplyOfACollectedSettlementIsRefusedAndCollectsNothingAgain() => A4World.Run(async w =>
    {
        var (near, key) = (w.Cities[0], Round14Tools.NewKey());
        var waiting = await w.Get<Approval>(w.Near2, $"approvals/{near.Approval}");
        await w.Post<Approval>(w.Near2, $"approvals/{near.Approval}/decision", new ApprovalConfirmation("approve", waiting.CommandDigest), 1);
        Task<(int Status, string Body)> Collect() => w.Ask(w.Near1, HttpMethod.Post, $"settlements/{near.Settlement}/decision", new SettlementDecision("approve", ExternalReference: "TRX-14001", CollectionMethod: "transfer"), 2, key);
        Assert.Equal(200, (await Collect()).Status);
        await BlankAsync(w.Db, key);
        Expired(await Collect());
        await using var db = w.Db();
        Assert.Equal(1, await db.Set<Nuqla.Domain.Finance.CashRemittance>().CountAsync(r => r.SettlementId == near.Settlement));
    });

    private static Task FillAsync(Round14Database w, int count, string expires) => Sql(w, $$"""
        INSERT INTO foundation.idempotency_records(actor_id, operation_id, request_key, request_hash, status_code, response_json, created_at, expires_at)
        SELECT gen_random_uuid(), 'round14', '{{expires}}-' || lpad(n::text, 16, '0'), repeat('a', 64), 200,
            jsonb_build_object('id', gen_random_uuid(), 'name', 'Invented person ' || n, 'text', repeat('x', 400)),
            timestamptz '{{expires}}' - interval '30 days', timestamptz '{{expires}}' FROM generate_series(1, {{count}}) n
        """);

    private static async Task Sql(Round14Database w, string sql) { await using var db = w.Db(); db.Database.SetCommandTimeout(120); await db.Database.ExecuteSqlRawAsync(sql.Replace("{", "{{").Replace("}", "}}")); }

    private static async Task<long> Number(Round14Database w, string sql) { await using var db = w.Db(); var query = "SELECT (" + sql + ")::bigint AS \"Value\""; return await db.Database.SqlQueryRaw<long>(query).SingleAsync(); }

    /// <summary>Twenty thousand expired replies go in bounded steps, every key stays, and young replies are untouched.</summary>
    [PostgresFact]
    public async Task ALargeBacklogIsErasedInBoundedStepsAndEveryKeyStays()
    {
        await using var w = await Round14Database.CreateAsync();
        await FillAsync(w, 20_000, "2026-12-31"); await FillAsync(w, 500, "2027-01-02");
        var size = await Number(w, "SELECT sum(pg_column_size(response_json)) FROM foundation.idempotency_records");
        var (passes, erased, most) = (0, 0, 0);
        for (int count; (count = await Pass()) > 0; passes++) { erased += count; most = Math.Max(most, count); Assert.True(passes < 200, "The backlog never ends."); }
        Assert.Equal(20_000, erased);
        Assert.InRange(most, 1, 10_000);
        Assert.Equal(20_500, await Number(w, "SELECT count(*) FROM foundation.idempotency_records"));
        Assert.Equal(500, await Number(w, "SELECT count(*) FROM foundation.idempotency_records WHERE response_json <> 'null'::jsonb"));
        Assert.Equal(0, await Number(w, "SELECT count(*) FROM foundation.idempotency_records WHERE expires_at < '2027-01-01' AND response_json::text LIKE '%Invented person%'"));
        Assert.InRange(await Number(w, "SELECT sum(pg_column_size(response_json)) FROM foundation.idempotency_records"), 1, size / 20);
        // The erased ones leave the index the cleaner reads, so an idle pass stays cheap however many keys there are.
        Assert.Equal(1, await Number(w, "SELECT count(*) FROM pg_indexes WHERE tablename = 'idempotency_records' AND indexdef LIKE '%(expires_at)%WHERE%response_json%'"));
        async Task<int> Pass() { await using var db = w.Db(); return await CleanAsync(db, w.Clock); }
    }

    [PostgresFact]
    public async Task TheBoundaryOfAReplyIsItsExactExpiry()
    {
        await using var w = await Round14Database.CreateAsync();
        await using var db = w.Db();
        IdempotencyRecord Record(string key, DateTimeOffset expires) => new(Guid.NewGuid(), "round14", key.PadRight(16, '-'), new string('a', 64), 200, "{\"a\":1}", expires.AddDays(-30), expires);
        db.AddRange(Record("before", w.Clock.Now.AddMicroseconds(-1)), Record("at", w.Clock.Now), Record("after", w.Clock.Now.AddMicroseconds(1)));
        await db.SaveChangesAsync();
        Assert.Equal(2, await CleanAsync(db, w.Clock));
        Assert.Equal(0, await CleanAsync(db, w.Clock));
        Assert.Equal("after-----------", await w.Db().IdempotencyRecords.Where(r => r.ResponseJson != "null").Select(r => r.Key).SingleAsync());
    }

    /// <summary>Two servers clean at once while a request repeats an expired key: no deadlock, no second effect.</summary>
    [PostgresFact]
    public async Task CleanersAndARepeatAtOnceNeverRunTheRequestAgain()
    {
        await using var w = await Round14Database.CreateAsync();
        await FillAsync(w, 3_000, "2026-12-31");
        var (actor, key, runs) = (Guid.NewGuid(), Guid.NewGuid().ToString("N"), 0);
        async Task<Exception?> Run() => await Record.ExceptionAsync(async () =>
        {
            await using var db = w.Db();
            await new IdempotentCommand(db, new EfUnitOfWork(db), w.Clock).ExecuteAsync(actor, "round14", key, new { }, "round14:lock", () => { Interlocked.Increment(ref runs); return Task.FromResult("done"); }, default);
        });
        Assert.Null(await Run());
        await AgeAsync(w.Db(), key, TimeSpan.FromDays(31));
        async Task Clean() { for (var i = 0; i < 50; i++) { await using var db = w.Db(); if (await CleanAsync(db, w.Clock) == 0) return; } }
        var repeats = Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Run()));
        await Task.WhenAll(Clean(), Clean(), repeats);
        Assert.All(await repeats, e => Assert.Equal(409, Assert.IsType<AppFault>(e).Status));
        Assert.Equal(1, runs);
        Assert.Equal(0, await Number(w, "SELECT count(*) FROM foundation.idempotency_records WHERE response_json <> 'null'::jsonb"));
    }

    /// <summary>Staff who acted on an account hold a copy of its name and number in their own stored replies. The final
    /// erasure of the account takes them too.</summary>
    [PostgresFact]
    public Task AnErasedPersonLeavesNoCopyInTheStoredRepliesOfStaff() => A4World.Run(async w =>
    {
        var (person, other) = (new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", w.Clock.Now), new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", w.Clock.Now));
        person.UpdateProfile("Somebody leaving", null, null); other.UpdateProfile("Somebody staying", null, null);
        var report = new Nuqla.Domain.Safety.Incident(Nuqla.Domain.Safety.Incident.Other, "Please call me", w.Clock.Now, person.Id, "rider", null, null, null);
        await w.StoreAsync(person, other); await w.StoreAsync(report);
        foreach (var one in new[] { person, other })
            foreach (var action in new[] { "suspend", "reactivate" })
            {
                var version = Round14Tools.VersionIn(await w.Text(w.Owner, $"riders/{one.Id}"));
                var done = await w.Ask(w.Owner, HttpMethod.Post, $"riders/{one.Id}/account-actions", new AccountAction(action, action == "suspend" ? "misconduct" : "review_completed"), version);
                Assert.True(done.Status == 200, Round14Tools.Masked(done.Body));
            }
        var assigned = await w.Ask(w.Owner, HttpMethod.Post, $"incidents/{report.Id}/assignment", new IncidentAssignment(w.Owner.Id), 1);
        Assert.True(assigned.Status == 200, Round14Tools.Masked(assigned.Body));
        await w.Db().ChangeAsync<UserAccount>(a => a.Id == person.Id, a => a.RequestDeletion());
        await w.StoreAsync(new AccountDeletion(Guid.NewGuid(), person.Id, "privacy", null, w.Clock.Now.AddDays(-31)));
        await using (var db = w.Db()) Assert.Equal(1, await new AccountPrivacyService(db, null!, new EfUnitOfWork(db), null!, null!, w.Clock).EraseDueAsync(default));
        async Task<int> Copies(string text)
        {
            await using var db = w.Db();
            return await db.Database.SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM foundation.idempotency_records WHERE position({text} in response_json::text) > 0""").SingleAsync();
        }
        Assert.Equal((0, 0, 2, 2), (await Copies(person.Phone), await Copies("Somebody leaving"), await Copies(other.Phone), await Copies("Somebody staying")));
        await using var after = w.Db();
        Assert.Equal(5, await after.IdempotencyRecords.CountAsync(r => r.OperationId == "changeRiderAccount" || r.OperationId == "assignIncident"));
    });
}
