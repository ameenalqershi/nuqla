using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Trips;
using Nuqla.Domain.Dispatch;
using Nuqla.Infrastructure.Dispatch;
using Nuqla.Infrastructure.Persistence.Configurations;
using Npgsql;

namespace Nuqla.IntegrationTests.Dispatch;

public sealed class DispatchOfferPersistenceTests
{
    private sealed class OfferDb(DbContextOptions<OfferDb> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder b) => DispatchConfiguration.Apply(b);
    }

    [Fact]
    public void Mapping_has_revision_unique_acceptance_and_concurrency_token()
    {
        using var db = new OfferDb(new DbContextOptionsBuilder<OfferDb>()
            .UseNpgsql("Host=localhost;Database=nuqla_test;Username=nuqla_test").Options);
        var sql = db.Database.GenerateCreateScript();
        Assert.Contains("CREATE UNIQUE INDEX", sql);
        Assert.Contains("WHERE \"State\" = 'Accepted'", sql);
        Assert.Contains("ck_offer_state", sql);
        Assert.True(db.Model.FindEntityType(typeof(DispatchOffer))!.FindProperty(nameof(DispatchOffer.Version))!.IsConcurrencyToken);
    }

    [Fact]
    public void Default_shared_context_explicitly_includes_migrated_dispatch_mapping()
    {
        using var db = new Nuqla.Infrastructure.Persistence.NuqlaDbContext(
            new DbContextOptionsBuilder<Nuqla.Infrastructure.Persistence.NuqlaDbContext>()
                .UseNpgsql("Host=localhost;Database=nuqla_test;Username=nuqla_test").Options);
        var entity = db.Model.FindEntityType(typeof(DispatchOffer));
        Assert.NotNull(entity);
        Assert.Equal("dispatch", entity.GetSchema());
        Assert.Equal("offers", entity.GetTableName());
        Assert.True(entity.FindProperty(nameof(DispatchOffer.Version))!.IsConcurrencyToken);
        Assert.Contains(db.Database.GetMigrations(), m => m.EndsWith("_DispatchOfferStorage", StringComparison.Ordinal));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [PostgresFact]
    public async Task Competing_transactions_allow_one_accepted_offer_for_trip_revision()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var connection = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", connection.Database ?? "", StringComparison.Ordinal);
        connection.Database = "nuqla_dispatch_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<OfferDb>().UseNpgsql(connection.ConnectionString).Options;
        var now = new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
        var trip = Guid.NewGuid();
        var rider = Guid.NewGuid();
        var category = Guid.NewGuid();
        DispatchOffer Create() => new(Guid.NewGuid(), trip, rider, Guid.NewGuid(), Guid.NewGuid(), category,
            1, 1, 1, 2, new(15.34, 44.21), now, now.AddSeconds(60));
        var a = Create();
        var b = Create();
        await using var setup = new OfferDb(options);
        var created = false;
        try
        {
            created = await setup.Database.EnsureCreatedAsync();
            Assert.True(created);
            setup.AddRange(a, b);
            await setup.SaveChangesAsync();
            await using (var denied = new OfferDb(options))
            {
                var store = new EfDispatchOfferStore(denied);
                Assert.Null(await store.ReadOwnedAsync(b.CaptainId, a.Id, default));
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    store.LoadOwnedForUpdateAsync(trip, a.CaptainId, a.Id, default));
                await using var tx = await denied.Database.BeginTransactionAsync();
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    store.LoadOwnedForUpdateAsync(trip, a.CaptainId, a.Id, default));
            }

            // Both contexts attempt acceptance under the real trip advisory lock.
            // This test intentionally does NOT supersede the losing offer: the DB
            // uniqueness constraint must independently reject its accepted state.
            async Task<bool> Accept(DispatchOffer candidate)
            {
                await using var db = new OfferDb(options);
                await using var tx = await db.Database.BeginTransactionAsync();
                var key = TripTransaction.LockKey(trip);
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
                var store = new EfDispatchOfferStore(db);
                var offer = await store.LoadOwnedForUpdateAsync(trip, candidate.CaptainId, candidate.Id, default);
                Assert.NotNull(offer);
                offer.Accept(candidate.CaptainId, 1, 2, now.AddSeconds(1));
                try
                {
                    await db.SaveChangesAsync();
                    await tx.CommitAsync();
                    return true;
                }
                catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                {
                    return false;
                }
            }
            var results = await Task.WhenAll(Accept(a), Accept(b));
            Assert.Single(results, x => x);
            await using var verify = new OfferDb(options);
            var rows = await verify.Set<DispatchOffer>().AsNoTracking().ToListAsync();
            var winner = Assert.Single(rows, x => x.State == DispatchOfferState.Accepted);
            var loser = Assert.Single(rows, x => x.State == DispatchOfferState.Pending);
            Assert.Equal(2L, winner.Version);
            Assert.Equal(2L, winner.AssignedTripVersion);
            Assert.Equal(1L, loser.Version);
            Assert.Null(loser.AssignedTripVersion);

            // Explicit rollback must restore the original competitor.
            await using (var rollback = new OfferDb(options))
            {
                await using var tx = await rollback.Database.BeginTransactionAsync();
                var key = TripTransaction.LockKey(trip);
                await rollback.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
                var store = new EfDispatchOfferStore(rollback);
                var pending = Assert.Single(await store.LoadPendingCompetitorsAsync(trip, winner.Id, default));
                pending.Supersede(1, now.AddSeconds(2));
                await rollback.SaveChangesAsync();
                await tx.RollbackAsync();
            }
            Assert.Equal(DispatchOfferState.Pending, (await verify.Set<DispatchOffer>().AsNoTracking()
                .SingleAsync(x => x.Id == loser.Id)).State);
        }
        finally
        {
            if (created) await setup.Database.EnsureDeletedAsync();
        }
    }

    [PostgresFact]
    public async Task Only_an_offer_that_can_be_taken_now_replaces_a_live_one()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", connection.Database ?? "", StringComparison.Ordinal);
        connection.Database = "nuqla_renewal_" + Guid.NewGuid().ToString("N") + "_test";
        await using var db = new OfferDb(new DbContextOptionsBuilder<OfferDb>().UseNpgsql(connection.ConnectionString).Options);
        var start = new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
        var now = start.AddSeconds(20);
        var created = false;
        try
        {
            created = await db.Database.EnsureCreatedAsync();
            Assert.True(created);
            var old = new DispatchOffer(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                1, 1, 1, 2, new(15.34, 44.21), start, start.AddSeconds(60));
            old.BindPickupMetrics(100, 20, start);
            db.Add(old);
            await db.SaveChangesAsync();

            async Task<Guid> Renew(DateTimeOffset issued, DateTimeOffset expires)
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync();
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({TripTransaction.LockKey(old.TripId)}, 0))");
                var next = new DispatchOffer(Guid.NewGuid(), old.TripId, old.RiderId, old.CaptainId, old.VehicleId, old.CategoryId,
                    1, 1, 2, 2, old.Pickup, issued, expires);
                next.BindPickupMetrics(90, 18, issued);
                await new EfDispatchOfferStore(db).StageReplacementAsync(old.Id, next, now, default);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return next.Id;
            }

            foreach (var (issued, expires) in new[] { (start, now), (start, now.AddSeconds(-5)), (now.AddSeconds(1), old.ExpiresAt) })
            {
                Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Renew(issued, expires))).Status);
                Assert.True((await db.Set<DispatchOffer>().AsNoTracking().SingleAsync()).IsAvailableTo(old.CaptainId, now));
            }
            var renewed = await Renew(now, old.ExpiresAt);
            var live = Assert.Single(await db.Set<DispatchOffer>().AsNoTracking().ToListAsync(), o => o.IsAvailableTo(old.CaptainId, now));
            Assert.Equal(renewed, live.Id);
        }
        finally
        {
            if (created) await db.Database.EnsureDeletedAsync();
        }
    }
}
