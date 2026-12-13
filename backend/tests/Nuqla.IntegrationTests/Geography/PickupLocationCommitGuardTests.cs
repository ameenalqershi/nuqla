using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Npgsql;

namespace Nuqla.IntegrationTests.Geography;

public sealed class PickupLocationCommitGuardTests
{
    [PostgresFact]
    public async Task Persisted_location_evidence_is_fenced_and_changed_row_is_rejected()
    {
        var source=Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(source));
        var cs=new NpgsqlConnectionStringBuilder(source);
        Assert.EndsWith("_test",cs.Database??"",StringComparison.Ordinal);
        cs.Database="nuqla_pickup_guard_"+Guid.NewGuid().ToString("N")+"_test";
        var options=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options,cs.ConnectionString);
        await using var setup=new NuqlaDbContext(options.Options);
        var created=false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created=true;
            await DatabaseMigrator.MigrateAsync(setup);
            var now=DateTimeOffset.UtcNow;
            // PostgreSQL timestamp precision is microseconds.
            now=new DateTimeOffset(now.Ticks-now.Ticks%10,TimeSpan.Zero);
            var clock=new Clock(now);
            var policy=new LocationAcceptancePolicy(TimeSpan.FromMinutes(2),TimeSpan.Zero,100);
            var captain=new UserAccount(Guid.NewGuid(),IdentityTestHost.Phone(),"captain",now);
            var zone=new ServiceZone(Guid.NewGuid(),Guid.NewGuid(),"Test zone",
                [new(15,44),new(15,45),new(16,45),new(16,44)],true,10000);
            var point=new GeoCoordinate(15.4,44.4);
            await using (var seedCatalog = await new EfUnitOfWork(setup).BeginAsync(ZoneCatalogTransaction.LockKey,default))
            {
                setup.Add(captain);
                new ZoneRepository(setup).Add(zone);
                await seedCatalog.CommitAsync(default);
            }
            var lockKey=TrackingTransaction.LockKey(captain.Id);
            await using(var seed=new NuqlaDbContext(options.Options))
            await using(var tx=await new EfUnitOfWork(seed).BeginAsync(lockKey,default))
            {
                await new TrackingRepository(seed).StoreLatestAsync(captain.Id,
                    new(new(15.3,44.3),now,10,1),default);
                await tx.CommitAsync(default);
            }
            await using var db=new NuqlaDbContext(options.Options);
            var roads=new Roads(clock);
            var service=new FleetGeographyService(new TrackingRepository(db),new ZoneRepository(db),roads,policy,clock);
            var estimate=Assert.IsType<PickupEstimate>(await service.GetPickupEstimateAsync(captain.Id,point,default));
            var guard=new PickupLocationCommitGuard(new PostgresPickupLocationReadFence(db),
                new PostgresZoneCatalogReadFence(db),new ZoneRepository(db),policy,clock);
            await Assert.ThrowsAsync<InvalidOperationException>(()=>guard.RequireCurrentAsync(estimate,point,default));
            // Even holding the zone and exact captain locks is insufficient
            // without the authoritative fleet eligibility lock.
            await using(var tx=await new EfUnitOfWork(db).BeginAsync(ZoneCatalogTransaction.LockKey,default))
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey},0))");
                var missingFleet=await Assert.ThrowsAsync<InvalidOperationException>(()=>guard.RequireCurrentAsync(estimate,point,default));
                Assert.Contains("Fleet eligibility lock",missingFleet.Message);
            }
            await using(var tx=await new EfUnitOfWork(db).BeginAsync("fleet:eligibility",default))
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({ZoneCatalogTransaction.LockKey},0))");
                await Assert.ThrowsAsync<InvalidOperationException>(()=>guard.RequireCurrentAsync(estimate,point,default));
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey},0))");
                await guard.RequireCurrentAsync(estimate,point,default);
                await using var other=new NuqlaDbContext(options.Options);
                await using var writer=await other.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                var blocked=await Assert.ThrowsAsync<PostgresException>(()=>other.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM geography.captain_locations WHERE \"CaptainId\"={captain.Id} FOR UPDATE NOWAIT"));
                Assert.Equal(PostgresErrorCodes.LockNotAvailable,blocked.SqlState);
                await writer.RollbackAsync();
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>guard.RequireCurrentAsync(estimate,new(15.5,44.4),default))).Status);
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>guard.RequireCurrentAsync(
                    estimate with{CaptainId=Guid.NewGuid()},point,default))).Status);
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>guard.RequireCurrentAsync(
                    estimate with{DurationSeconds=1},point,default))).Status);
                Assert.NotNull(db.Database.CurrentTransaction);
            }
            // A direct same-sequence coordinate modification cannot reuse the old full evidence.
            await using(var update=new NuqlaDbContext(options.Options))
                await update.Database.ExecuteSqlInterpolatedAsync($"UPDATE geography.captain_locations SET \"Latitude\"=15.35 WHERE \"CaptainId\"={captain.Id}");
            await using(var tx=await new EfUnitOfWork(db).BeginAsync("fleet:eligibility",default))
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({ZoneCatalogTransaction.LockKey},0))");
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey},0))");
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>guard.RequireCurrentAsync(estimate,point,default))).Status);
            }
            var newer=Assert.IsType<PickupEstimate>(await service.GetPickupEstimateAsync(captain.Id,point,default));
            await using(var tx=await new EfUnitOfWork(db).BeginAsync("fleet:eligibility",default))
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({ZoneCatalogTransaction.LockKey},0))");
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey},0))");
                await guard.RequireCurrentAsync(newer,point,default);
                clock.Current=now.AddMinutes(3);
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>guard.RequireCurrentAsync(newer,point,default))).Status);
            }
            Assert.Equal(2,roads.Calls);
        }
        finally {if(created)await setup.Database.EnsureDeletedAsync();}
    }
    private sealed class Clock(DateTimeOffset now):TimeProvider
    {
        public DateTimeOffset Current{get;set;}=now;
        public override DateTimeOffset GetUtcNow()=>Current;
    }
    private sealed class Roads(Clock clock):IRoadRouteProvider
    {
        public int Calls{get;private set;}
        public Task<RoadRouteMetrics> ComputeAsync(GeoCoordinate origin,GeoCoordinate destination,CancellationToken ct)
        {Calls++;return Task.FromResult(new RoadRouteMetrics(1500,90,clock.GetUtcNow()));}
    }
}
