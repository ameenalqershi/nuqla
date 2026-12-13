using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Nuqla.Infrastructure.Persistence;
using Npgsql;
using System.Net;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES")) &&
            Environment.GetEnvironmentVariable("NUQLA_REQUIRE_POSTGRES") != "1")
            Skip = "Set NUQLA_TEST_POSTGRES to an isolated *_test database; mandatory in CI.";
    }
}

public sealed class PostgresFoundationTests
{
    private static NuqlaDbContext Context(string connection)
    {
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, connection);
        return new NuqlaDbContext(options.Options);
    }

    private static string Connection()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection), "An isolated PostgreSQL database is mandatory in CI.");
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        return builder.ConnectionString;
    }

    [Fact]
    public void MigrationSnapshotMatchesCurrentModel()
    {
        using var db = Context("Host=localhost;Database=nuqla_test;Username=nuqla_test");
        Assert.NotEmpty(db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task MissingDatabaseIsNotReadyButProcessIsLive()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:Nuqla"] = "" })));
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);
    }

    [PostgresFact]
    public async Task MigrationsAreRepeatableAndReadinessUsesRealDatabase()
    {
        var connection = Connection();
        await using var db = Context(connection);
        await DatabaseMigrator.MigrateAsync(db);
        await DatabaseMigrator.MigrateAsync(db);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal(db.Database.GetMigrations().Count(), (await db.Database.GetAppliedMigrationsAsync()).Count());
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:Nuqla"] = connection })));
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
    }

    [PostgresFact]
    public async Task TransactionRollbackDoesNotPersistOutboxOrIdempotencyRecord()
    {
        var connection = Connection();
        var eventId = Guid.NewGuid();
        var actor = Guid.NewGuid();
        await using (var db = Context(connection))
        {
            await DatabaseMigrator.MigrateAsync(db);
            await using var transaction = await db.Database.BeginTransactionAsync();
            db.OutboxMessages.Add(new OutboxMessage(eventId, "trip.changed", """{"version":1}""", DateTimeOffset.UtcNow));
            db.IdempotencyRecords.Add(Record(actor, "bookTrip"));
            await db.SaveChangesAsync();
            await transaction.RollbackAsync();
        }
        await using var verify = Context(connection);
        Assert.False(await verify.OutboxMessages.AnyAsync(x => x.Id == eventId));
        Assert.False(await verify.IdempotencyRecords.AnyAsync(x => x.ActorId == actor));
    }

    [PostgresFact]
    public async Task CommittedRecordsSurviveFreshContextAndDuplicateScopeIsRejected()
    {
        var connection = Connection();
        var actor = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        await using (var db = Context(connection))
        {
            await DatabaseMigrator.MigrateAsync(db);
            await using var tx = await db.Database.BeginTransactionAsync();
            db.OutboxMessages.Add(new OutboxMessage(eventId, "trip.changed", """{"version":1}""", DateTimeOffset.UtcNow));
            db.IdempotencyRecords.Add(Record(actor, "bookTrip"));
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        await using (var db = Context(connection))
        {
            Assert.NotNull(await db.OutboxMessages.FindAsync(eventId));
            Assert.Equal(201, (await db.IdempotencyRecords.SingleAsync(x => x.ActorId == actor)).StatusCode);
            db.IdempotencyRecords.Add(Record(actor, "transferFunds"));
            db.IdempotencyRecords.Add(Record(Guid.NewGuid(), "bookTrip"));
            await db.SaveChangesAsync();
        }
        await using (var duplicate = Context(connection))
        {
            duplicate.IdempotencyRecords.Add(Record(actor, "bookTrip"));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        }
    }

    [PostgresFact]
    public async Task DatabaseRejectsInvalidHashEvenWhenApplicationIsBypassed()
    {
        var connection = Connection();
        await using var db = Context(connection);
        await DatabaseMigrator.MigrateAsync(db);
        var actor = Guid.NewGuid();
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($$"""
            INSERT INTO foundation.idempotency_records
              (actor_id,operation_id,request_key,request_hash,status_code,response_json,created_at,expires_at)
            VALUES ({{actor}},'bookTrip','valid-test-key-123456789','bad',201,'{}'::jsonb,now(),now()+interval '1 hour')
            """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
    }

    private static IdempotencyRecord Record(Guid actor, string operation)
    {
        var now = DateTimeOffset.UtcNow;
        return new(actor, operation, "valid-test-key-123456789", new string('a', 64), 201, "{}", now, now.AddHours(1));
    }
}
