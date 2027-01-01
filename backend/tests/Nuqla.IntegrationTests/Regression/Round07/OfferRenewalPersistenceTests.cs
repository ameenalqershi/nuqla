using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Trips;
using Nuqla.Domain.Dispatch;
using Nuqla.Infrastructure.Dispatch;
using Nuqla.Infrastructure.Persistence.Configurations;

namespace Nuqla.IntegrationTests.Regression.Round07;

public sealed class OfferRenewalPersistenceTests
{
    private sealed class OfferDb(DbContextOptions<OfferDb> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder b) => DispatchConfiguration.Apply(b);
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static Task Lock(OfferDb db, Guid trip) => db.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(hashtextextended({TripTransaction.LockKey(trip)}, 0))");

    private static async Task InDatabase(Func<OfferDb, DispatchOffer, Task> test)
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_round7_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<OfferDb>().UseNpgsql(cs.ConnectionString).Options;
        await using var db = new OfferDb(options);
        var created = false;
        try
        {
            created = await db.Database.EnsureCreatedAsync();
            Assert.True(created);
            var old = new DispatchOffer(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), Guid.NewGuid(), 1, 1, 1, 2, new(15.34, 44.21), Now, Now.AddSeconds(60));
            old.BindPickupMetrics(100, 20, Now);
            db.Add(old);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            await test(db, old);
        }
        finally
        {
            if (created) await db.Database.EnsureDeletedAsync();
        }
    }

    private static DispatchOffer Renewal(DispatchOffer old, DateTimeOffset issued, DateTimeOffset expires)
    {
        var next = new DispatchOffer(Guid.NewGuid(), old.TripId, old.RiderId, old.CaptainId,
            old.VehicleId, old.CategoryId, old.TripVersion, old.CategoryVersion, old.DutyVersion + 1,
            old.Passengers, old.Pickup, issued, expires);
        next.BindPickupMetrics(90, 18, issued);
        return next;
    }

    // Renewal must not revoke an available offer now and replace it by one
    // that will only become available in the future. Tests the storage boundary
    // directly; the normal issuance participant has additional guards.
    [PostgresFact]
    public Task FutureDatedRenewalCannotCreateAvailabilityGap() => InDatabase(async (db, old) =>
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await Lock(db, old.TripId);
        var at = Now.AddSeconds(5);
        var next = Renewal(old, Now.AddSeconds(30), old.ExpiresAt);
        await Assert.ThrowsAsync<AppFault>(() => new EfDispatchOfferStore(db).StageReplacementAsync(old.Id, next, at, default));
        await tx.RollbackAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(DispatchOfferState.Pending, (await db.Set<DispatchOffer>().SingleAsync()).State);
    });

    [PostgresFact]
    public Task AlreadyExpiredRenewalCannotReplaceLiveOffer() => InDatabase(async (db, old) =>
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await Lock(db, old.TripId);
        var at = Now.AddSeconds(20);
        var next = Renewal(old, Now.AddSeconds(1), Now.AddSeconds(10));
        await Assert.ThrowsAsync<AppFault>(() => new EfDispatchOfferStore(db).StageReplacementAsync(old.Id, next, at, default));
        await tx.RollbackAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(DispatchOfferState.Pending, (await db.Set<DispatchOffer>().SingleAsync()).State);
    });

    [PostgresFact]
    public Task ValidRenewalRollbackRestoresPreviousOffer() => InDatabase(async (db, old) =>
    {
        var at = Now.AddSeconds(5);
        var next = Renewal(old, at, old.ExpiresAt);
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await Lock(db, old.TripId);
            await new EfDispatchOfferStore(db).StageReplacementAsync(old.Id, next, at, default);
            await db.SaveChangesAsync();
            Assert.Equal(2, await db.Set<DispatchOffer>().CountAsync());
            await tx.RollbackAsync();
        }
        db.ChangeTracker.Clear();
        var restored = await db.Set<DispatchOffer>().SingleAsync();
        Assert.Equal(old.Id, restored.Id);
        Assert.True(restored.IsAvailableTo(old.CaptainId, at));
    });
}
