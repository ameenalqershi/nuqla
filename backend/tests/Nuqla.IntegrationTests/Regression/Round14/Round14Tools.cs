using System.Text.Json;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Trips;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Regression.Round14;

/// <summary>A theory of cases that each need PostgreSQL, under the same rule as <see cref="PostgresFactAttribute"/>.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class PostgresTheoryAttribute : TheoryAttribute
{
    public PostgresTheoryAttribute() => Skip = new PostgresFactAttribute().Skip;
}

/// <summary>An empty migrated database of its own, for tests that need no host.</summary>
internal sealed class Round14Database : IAsyncDisposable
{
    private readonly DbContextOptions<NuqlaDbContext> options;
    private Round14Database(DbContextOptions<NuqlaDbContext> options) => this.options = options;
    public TestClock Clock { get; } = new() { Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero) };
    public NuqlaDbContext Db() => new(options);

    public static async Task<Round14Database> CreateAsync()
    {
        var pg = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", pg.Database ?? "", StringComparison.Ordinal);
        pg.Database = "nuqla_r14_" + Guid.NewGuid().ToString("N")[..16] + "_test";
        var builder = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(builder, pg.ConnectionString);
        var world = new Round14Database(builder.Options);
        await using var db = world.Db();
        await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
        await DatabaseMigrator.MigrateAsync(db);
        return world;
    }

    public async ValueTask DisposeAsync() { await using var db = Db(); await db.Database.EnsureDeletedAsync(); }
}

/// <summary>Holds one of the application's own locks, so a request can be stopped exactly where it waits for that
/// lock, the world changed meanwhile, and the request let go.</summary>
internal sealed class Barrier : IAsyncDisposable
{
    private readonly NuqlaDbContext db;
    private IDbContextTransaction? tx;
    private Barrier(NuqlaDbContext db) => this.db = db;

    public static async Task<Barrier> HoldAsync(NuqlaDbContext db, string key)
    {
        var barrier = new Barrier(db) { tx = await db.Database.BeginTransactionAsync() };
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
        return barrier;
    }

    /// <summary>Returns once the request waits for a lock; fails if it answered without waiting.</summary>
    public async Task ReachedByAsync(Task request)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            Assert.False(request.IsCompleted, "The request answered without waiting for the lock.");
            if (await db.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM pg_locks l JOIN pg_database d ON d.oid = l.database
                WHERE d.datname = current_database() AND l.locktype = 'advisory' AND NOT l.granted
                """).SingleAsync() > 0) return;
            await Task.Delay(20);
        }
        Assert.Fail("The request never waited for the lock.");
    }

    public async Task ReleaseAsync() { if (tx is { } held) { tx = null; await held.RollbackAsync(); await held.DisposeAsync(); } }
    public async ValueTask DisposeAsync() { await ReleaseAsync(); await db.DisposeAsync(); }
}

internal static class Round14Tools
{
    public static string NewKey() => "r14-" + Guid.NewGuid().ToString("N");

    /// <summary>Gives an assigned trip to somebody else, or to nobody, as a reassignment leaves it. The offers and
    /// vehicles behind a reassignment have their own tests, so the guard that asks for their history is set aside.</summary>
    /// <param name="locked">The trip lock is already held by a <see cref="Barrier"/> of the test.</param>
    public static async Task ReplaceCaptainAsync(this C2TripWorld w, Guid trip, Guid? captain, bool locked = false)
    {
        await using var db = w.Db();
        await using var tx = await new EfUnitOfWork(db).BeginAsync(locked ? NewKey() : TripTransaction.LockKey(trip), default);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica");
        var row = await db.Set<TripLifecycle>().SingleAsync(t => t.Id == trip);
        if (row.CaptainId is { } old) row.ReleaseForReassignment(row.Version, old, row.OfferId!.Value, w.Clock.Now);
        await db.SaveChangesAsync();
        if (captain is { } next) row.Assign(row.Version, next, Guid.NewGuid(), w.Clock.Now);
        await tx.CommitAsync(default);
    }

    /// <summary>Evidence is public, so a failure never prints a number, not even an invented one.</summary>
    public static string Masked(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"[0-9]{9,}", "#");

    /// <summary>The version of an answer, or of the record inside it.</summary>
    public static long VersionIn(string json)
    {
        var root = JsonDocument.Parse(json).RootElement;
        return (root.TryGetProperty("version", out var own) ? own : root.EnumerateObject()
            .First(p => p.Value.ValueKind == JsonValueKind.Object && p.Value.TryGetProperty("version", out _)).Value.GetProperty("version")).GetInt64();
    }

    /// <summary>A captain on no trip, able to take one.</summary>
    public static async Task<UserAccount> FreeCaptainAsync(this C2TripWorld w, string name = "Free captain")
    {
        var account = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "captain", w.Clock.Now);
        account.UpdateProfile(name, null, null);
        await using var db = w.Db();
        db.Add(account); await db.SaveChangesAsync();
        return account;
    }

    public static async Task ChangeAsync<T>(this NuqlaDbContext context, System.Linq.Expressions.Expression<Func<T, bool>> which, Action<T> change) where T : class
    {
        await using var db = context;
        change(await db.Set<T>().SingleAsync(which));
        await db.SaveChangesAsync();
    }

    /// <summary>Moves a member of staff to another city, as their administrator would, or makes them a second owner.</summary>
    public static async Task MoveStaffAsync(this NuqlaDbContext context, Guid staff, Guid? city)
    {
        await using var db = context;
        Assert.Equal(1, await db.Set<StaffAssignment>().Where(a => a.ActorId == staff)
            .ExecuteUpdateAsync(a => a.SetProperty(x => x.CityId, city).SetProperty(x => x.Version, x => x.Version + 1)));
    }

    public static async Task<(int Status, string Body)> Ask(this A4World w, UserAccount who, HttpMethod method, string path, object? body = null, long? version = null, string? key = null)
    {
        using var request = new HttpRequestMessage(method, "/api/v1/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", w.Tokens[who.Id]);
        if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", key ?? NewKey());
        if (version is { } v) request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        using var response = await w.Client.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }
}
