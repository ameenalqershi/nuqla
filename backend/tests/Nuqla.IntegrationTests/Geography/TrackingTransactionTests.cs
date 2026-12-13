using System.Data;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Geography;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Npgsql;

namespace Nuqla.IntegrationTests.Geography;

public sealed class TrackingTransactionTests
{
    [PostgresFact]
    public async Task Write_guard_requires_read_committed_and_exact_captain_lock()
    {
        var source = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(source));
        Assert.EndsWith("_test", new NpgsqlConnectionStringBuilder(source).Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, source!);
        await using var db = new NuqlaDbContext(options.Options);
        var repo = new TrackingRepository(db);
        var captain = Guid.NewGuid();
        var other = Guid.NewGuid();
        // No schema or persisted test data needed; use actual PostgreSQL locks.
        await Assert.ThrowsAsync<InvalidOperationException>(() => repo.RequireWriteTransactionAsync(captain, default));
        await using (var wrongIsolation = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead))
        {
            var key = TrackingTransaction.LockKey(captain);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key},0))");
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.RequireWriteTransactionAsync(captain, default));
        }
        await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.RequireWriteTransactionAsync(captain, default));
            var fleetKey = "fleet:eligibility";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({fleetKey},0))");
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.RequireWriteTransactionAsync(captain, default));
            var key = TrackingTransaction.LockKey(captain);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key},0))");
            await repo.RequireWriteTransactionAsync(captain, default);
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.RequireWriteTransactionAsync(other, default));
            await transaction.RollbackAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => repo.RequireWriteTransactionAsync(captain, default));
    }
}
