using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Npgsql;

namespace Nuqla.IntegrationTests.Geography;

// Qualification against the actual serial production migrations, without activating
// any endpoints. Both repositories use one scoped NuqlaDbContext and transaction.
public sealed class MapFleetAtomicQualificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);

    [PostgresFact]
    public async Task Accepted_GPS_and_fleet_presence_commit_or_rollback_together()
    {
        var source = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(source));
        var cs = new NpgsqlConnectionStringBuilder(source);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_map_fleet_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Open() => new(options.Options);
        var captain = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "captain", []);
        var offline = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "captain", []);
        var initial = Now.AddSeconds(-10);
        var clock = new FixedClock();
        var policy = new LocationAcceptancePolicy(TimeSpan.FromMinutes(1), TimeSpan.Zero, 50);

        TrackingService Tracking(NuqlaDbContext db) =>
            new(new TrackingRepository(db), new EfUnitOfWork(db), clock, policy);
        FleetDispatchService Fleet(NuqlaDbContext db) =>
            new(new EfFleetCatalogStore(db), new EfFleetDutyStore(db), new UnusedEligibility(), clock);
        LocationUpdate Update(long seq, int seconds = 0) =>
            new(new(15.35, 44.2), Now.AddSeconds(seconds), 10, seq);

        async Task<bool> Stage(NuqlaDbContext db, AuthenticatedActor actor, LocationUpdate update)
        {
            var key = TrackingTransaction.LockKey(actor.Id);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key},0))");
            var accepted = await Tracking(db).StageOwnLocationAsync(actor, update, default);
            return await Fleet(db).StageAcceptedLocationAsync(actor.Id, accepted.RecordedAt, default);
        }

        async Task Verify(long sequence, long version, DateTimeOffset heartbeat)
        {
            await using var db = Open();
            var observation = await new TrackingRepository(db).GetLatestAsync(captain.Id, default);
            if (sequence == 0) Assert.Null(observation);
            else Assert.Equal(sequence, observation!.Sequence);
            var duty = await new EfFleetDutyStore(db).ReadAsync(captain.Id, default);
            Assert.Equal(DutyState.Online, duty.Snapshot.State);
            Assert.Equal(version, duty.Snapshot.Version);
            Assert.Equal(heartbeat, duty.Snapshot.LastHeartbeat);
        }

        await using var setup = Open();
        var created = false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await setup.GetService<IMigrator>().MigrateAsync("20261213042816_GeographyStorage");
            Assert.False(setup.Database.HasPendingModelChanges());
            setup.Add(new UserAccount(captain.Id, IdentityTestHost.Phone(), "captain", initial));
            setup.Add(new UserAccount(offline.Id, IdentityTestHost.Phone(), "captain", initial));
            await setup.SaveChangesAsync();
            // Store an accepted observation before upgrading from MAP to CAP.
            await Tracking(setup).UpdateOwnLocationAsync(offline, Update(1, -5), default);
            await DatabaseMigrator.MigrateAsync(setup);
            await DatabaseMigrator.MigrateAsync(setup);
            Assert.Empty(await setup.Database.GetPendingMigrationsAsync());
            Assert.Equal(setup.Database.GetMigrations().ToArray(),
                (await setup.Database.GetAppliedMigrationsAsync()).ToArray());
            var migrationIds = setup.Database.GetMigrations().ToArray();
            var geographyIndex = Array.IndexOf(migrationIds, "20261213042816_GeographyStorage");
            Assert.True(geographyIndex >= 0);
            Assert.Equal("20261213044008_FleetStorage", migrationIds[geographyIndex + 1]);
            await using (var upgraded = Open())
            {
                var before = await new TrackingRepository(upgraded).GetLatestAsync(offline.Id, default);
                Assert.NotNull(before);
                Assert.Equal(1, before.Sequence);
                Assert.Equal(Now.AddSeconds(-5), before.RecordedAt);
            }
            var duty = new CaptainDuty(captain.Id);
            duty.GoOnline(1, true, new FleetVehicle(Guid.NewGuid(), captain.Id, Guid.NewGuid(), 4, VehicleApproval.Approved), initial);
            setup.Add(new FleetDutyRecord(duty));
            await setup.SaveChangesAsync();

            // Caller rollback must undo both even after the SQL changes have been flushed.
            await using (var db = Open())
            {
                await using var tx = await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey, default);
                Assert.True(await Stage(db, captain, Update(1, -3)));
                await db.SaveChangesAsync();
            }
            await Verify(0, 2, initial);

            // Without the fleet lock the presence participant must reject the call.
            // The GPS staging must not survive caller rollback.
            await using (var db = Open())
            {
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TrackingTransaction.LockKey(captain.Id), default);
                var accepted = await Tracking(db).StageOwnLocationAsync(captain, Update(1, -3), default);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    Fleet(db).StageAcceptedLocationAsync(captain.Id, accepted.RecordedAt, default));
            }
            await Verify(0, 2, initial);

            // Two independently scoped callers racing on the same sequence:
            // only one commits both observations and presence.
            async Task<bool> Attempt()
            {
                await using var db = Open();
                await using var tx = await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey, default);
                try
                {
                    Assert.True(await Stage(db, captain, Update(1, -3)));
                    await tx.CommitAsync(default);
                    return true;
                }
                catch (AppFault ex) when (ex.Status == 409) { return false; }
            }
            var results = await Task.WhenAll(Attempt(), Attempt());
            Assert.Single(results, result => result);
            await Verify(1, 3, Now.AddSeconds(-3));

            // A rejected observation never stages fleet presence.
            await using (var db = Open())
            {
                await using var tx = await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey, default);
                var fault = await Assert.ThrowsAsync<AppFault>(() => Stage(db, captain, Update(2, 1)));
                Assert.Equal(400, fault.Status);
            }
            await Verify(1, 3, Now.AddSeconds(-3));

            // Valid GPS can be stored for an offline captain, but cannot make them online.
            await using (var db = Open())
            {
                await using var tx = await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey, default);
                Assert.False(await Stage(db, offline, Update(2)));
                await tx.CommitAsync(default);
            }
            await using (var db = Open())
            {
                Assert.Equal(2, (await new TrackingRepository(db).GetLatestAsync(offline.Id, default))!.Sequence);
                var offlineDuty = await new EfFleetDutyStore(db).ReadAsync(offline.Id, default);
                Assert.Equal(DutyState.Offline, offlineDuty.Snapshot.State);
                Assert.Null(offlineDuty.Snapshot.LastHeartbeat);
            }
        }
        finally
        {
            if (created) await setup.Database.EnsureDeletedAsync();
        }
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    // Heartbeats do not grant eligibility or approval. Fail if this path ever
    // attempts to consult an unimplemented authority.
    private sealed class UnusedEligibility : IFleetEligibilitySource
    {
        public Task<FleetEligibility?> GetAsync(Guid captainId, CancellationToken ct) =>
            throw new InvalidOperationException("No approval authority is supplied in this qualification.");
    }
}
