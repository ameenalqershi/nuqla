using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Regression.Round14;

/// <summary>The stored reply of a command: what the record accepts is what the database accepts, and both read the same.</summary>
public sealed class IdempotencyRecordTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static IdempotencyRecord Record(string json = "{}", DateTimeOffset? from = null, DateTimeOffset? to = null, int status = 200, string operation = "round14") =>
        new(Guid.NewGuid(), operation, Guid.NewGuid().ToString("N"), new string('a', 64), status, json, from ?? Now, to ?? Now.AddDays(30));

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 9)]
    [InlineData(4, 8)]
    public void ALifetimeThatIsEmptyOnceStoredIsRefused(int from, int to) =>
        Assert.ThrowsAny<ArgumentException>(() => Record(from: Now.AddTicks(from), to: Now.AddTicks(to)));

    [Theory]
    [InlineData(0, 10)]
    [InlineData(9, 10)]
    public void TheShortestStorableLifetimeIsAccepted(int from, int to)
    {
        var record = Record(from: Now.AddTicks(from), to: Now.AddTicks(to));
        Assert.Equal((Now, Now.AddTicks(10)), (record.CreatedAt, record.ExpiresAt));
    }

    [Theory]
    [InlineData("{\"note\":\"a\\u0000b\"}")]
    [InlineData("{\"a\\u0000b\":1}")]
    [InlineData("[{\"deep\":[\"\\u0000\"]}]")]
    [InlineData("\"\\u0000\"")]
    [InlineData("{\"note\":\"\\ud83d\"}")]
    [InlineData("{\"note\":\"\\ude97\\ud83d\"}")]
    public void AReplyTheDatabaseCannotHoldIsRefused(string json) => Assert.ThrowsAny<ArgumentException>(() => Record(json));

    [Theory]
    [InlineData("{\"note\":\"a\\\\u0000b\"}")]
    [InlineData("{\"note\":\"\\ud83d\\ude97 \u0646\u0642\u0644\u0629\"}")]
    [InlineData("true")]
    public void AnOrdinaryReplyIsAccepted(string json) => Assert.Equal(json, Record(json).ResponseJson);

    // An attribute is stored as UTF-8 and loses half a surrogate pair, so such text is written escaped and decoded in the test.
    [Theory]
    [InlineData("op\\0eration")]
    [InlineData("op\\ud83d")]
    public void AnOperationNameTheDatabaseCannotHoldIsRefused(string operation) => Assert.ThrowsAny<ArgumentException>(() => Record(operation: Regex.Unescape(operation)));

    [PostgresFact]
    public async Task ARecordReadsBackExactlyAsItWasWritten()
    {
        await using var w = await Round14Database.CreateAsync();
        var record = Record("{\"note\":\"🚗\"}", Now.AddTicks(7), Now.AddDays(30).AddTicks(7));
        await using (var db = w.Db()) { db.Add(record); await db.SaveChangesAsync(); }
        await using var read = w.Db();
        var stored = await read.IdempotencyRecords.AsNoTracking().SingleAsync(r => r.Key == record.Key);
        Assert.Equal((record.CreatedAt, record.ExpiresAt), (stored.CreatedAt, stored.ExpiresAt));
    }

    [PostgresFact]
    public async Task ACommandWhoseReplyCannotBeStoredLeavesNothingBehindAndCanBeSentAgain()
    {
        await using var w = await Round14Database.CreateAsync();
        var actor = Guid.NewGuid(); var key = Guid.NewGuid().ToString("N"); var bad = true; var runs = 0;
        async Task<string> Run()
        {
            await using var db = w.Db();
            return await new IdempotentCommand(db, new EfUnitOfWork(db), w.Clock).ExecuteAsync(actor, "round14", key, new { }, "round14:lock", () =>
            {
                runs++;
                db.Add(new Nuqla.Domain.Authorization.AuditEntry(actor, "round14.effect", "round14", actor, null, null, w.Clock.Now));
                return Task.FromResult(bad ? "a\0b" : "ok");
            }, default);
        }
        await Assert.ThrowsAnyAsync<Exception>(Run);
        await using (var db = w.Db())
        {
            Assert.Equal(0, await db.Set<Nuqla.Domain.Authorization.AuditEntry>().CountAsync());
            Assert.Equal(0, await db.IdempotencyRecords.CountAsync());
        }
        bad = false;
        Assert.Equal("ok", await Run()); Assert.Equal("ok", await Run());
        Assert.Equal(2, runs);
        await using var after = w.Db();
        Assert.Equal(1, await after.Set<Nuqla.Domain.Authorization.AuditEntry>().CountAsync());
    }
}
