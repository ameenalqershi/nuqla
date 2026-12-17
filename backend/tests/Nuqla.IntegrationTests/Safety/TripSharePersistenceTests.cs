using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Domain.Safety;
using Nuqla.Infrastructure.Safety;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Safety;

public sealed class TripSharePersistenceTests
{
    private static readonly string Schema = "saf_test_" + Guid.NewGuid().ToString("N");
    private sealed class QualificationContext(DbContextOptions<QualificationContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder b) =>
            TripShareGrantMapping.Configure(b.Entity<TripShareGrant>(), Schema);
    }

    private static QualificationContext Context(string connection) =>
        new(new DbContextOptionsBuilder<QualificationContext>().UseNpgsql(connection).Options);

    [Fact]
    public void ProductionModelStoresOnlyTheTokenDigest()
    {
        using var staged = Context("Host=localhost;Database=nuqla_test;Username=nuqla_test");
        var model = staged.Model.FindEntityType(typeof(TripShareGrant))!;
        Assert.Equal(Schema, model.GetSchema());
        Assert.Contains(model.GetIndexes(), x => x.IsUnique && x.Properties.Single().Name == nameof(TripShareGrant.TokenHash));
        using var production = new NuqlaDbContext(new DbContextOptionsBuilder<NuqlaDbContext>()
            .UseNpgsql("Host=localhost;Database=nuqla_test;Username=nuqla_test").Options);
        var stored = production.Model.FindEntityType(typeof(TripShareGrant))!;
        Assert.Equal("safety", stored.GetSchema());
        Assert.DoesNotContain(stored.GetProperties(), x => x.Name.Contains("Token") && x.Name != nameof(TripShareGrant.TokenHash));
        Assert.Equal(2, stored.GetForeignKeys().Count());
    }

    [PostgresFact]
    public async Task DurableGrantScopeLockAndRollback()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var builder = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        var connection = builder.ConnectionString;
        var trip = Guid.NewGuid();
        var other = Guid.NewGuid();
        var issuer = Guid.NewGuid();
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var grant = TripShareGrant.Issue(trip, issuer, now, now.AddMinutes(10), TimeSpan.FromMinutes(15), out var token);
        var second = TripShareGrant.Issue(other, Guid.NewGuid(), now, now.AddMinutes(10), TimeSpan.FromMinutes(15), out var otherToken);
        await using var setup = Context(connection);
        try
        {
            await setup.Database.ExecuteSqlRawAsync(setup.Database.GenerateCreateScript().Replace("{", "{{").Replace("}", "}}"));
            await using (var db = Context(connection))
            {
                var store = new EfTripShareGrantStore(db);
                await Assert.ThrowsAsync<InvalidOperationException>(() => store.StageAsync(grant, default));
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                await Assert.ThrowsAsync<InvalidOperationException>(() => store.StageAsync(grant, default));
                await Lock(db, trip);
                await store.StageAsync(grant, default);
                await Lock(db, other);
                await store.StageAsync(second, default);
                await Assert.ThrowsAsync<InvalidOperationException>(() => store.RevokeUnderLockAsync(trip, issuer, now, default));
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            await using (var db = Context(connection))
            {
                var store = new EfTripShareGrantStore(db);
                var loaded = Assert.IsType<TripShareGrant>(await store.FindCandidateAsync(token, default));
                Assert.Equal(grant.TokenHash, loaded.TokenHash);
                Assert.NotEqual(token, loaded.TokenHash);
                Assert.True(loaded.CanResolve(trip, token, now, true));
                Assert.Null(await store.FindCandidateAsync("invalid", default));
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                await Lock(db, trip);
                Assert.Null(await store.ReadUnderTripLockAsync(trip, otherToken, default));
                Assert.Equal(0, await store.RevokeUnderLockAsync(trip, Guid.NewGuid(), now.AddMinutes(1), default));
                Assert.Equal(1, await store.RevokeUnderLockAsync(trip, issuer, now.AddMinutes(1), default));
                Assert.Equal(0, await store.RevokeUnderLockAsync(trip, issuer, now.AddMinutes(2), default));
                await tx.RollbackAsync();
            }
            await using (var db = Context(connection))
            {
                var store = new EfTripShareGrantStore(db);
                Assert.Null((await store.FindCandidateAsync(token, default))!.RevokedAt);
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                await Lock(db, trip);
                Assert.Equal(1, await store.RevokeUnderLockAsync(trip, issuer, now.AddMinutes(1), default));
                await tx.CommitAsync();
            }
            await using (var db = Context(connection))
            {
                var store = new EfTripShareGrantStore(db);
                Assert.False((await store.FindCandidateAsync(token, default))!.CanResolve(trip, token, now.AddMinutes(2), true));
                Assert.True((await store.FindCandidateAsync(otherToken, default))!.CanResolve(other, otherToken, now.AddMinutes(2), true));
            }
        }
        finally
        {
            // Generated per-test schema name only, never the production schema.
            var drop = "DROP SCHEMA IF EXISTS \"" + Schema + "\" CASCADE";
            await setup.Database.ExecuteSqlRawAsync(drop);
        }
    }

    private static Task Lock(DbContext db, Guid trip) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"trip:" + trip}, 0))");
}
