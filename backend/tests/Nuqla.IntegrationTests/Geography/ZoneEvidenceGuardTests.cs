using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Domain.Geography;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Npgsql;

namespace Nuqla.IntegrationTests.Geography;

public sealed class ZoneEvidenceGuardTests
{
    [PostgresFact]
    public async Task Actual_catalog_fence_blocks_other_writes_until_caller_ends_and_rejects_changed_evidence()
    {
        var source = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(source));
        var cs = new NpgsqlConnectionStringBuilder(source);
        Assert.EndsWith("_test",cs.Database??"",StringComparison.Ordinal);
        cs.Database="nuqla_zone_guard_"+Guid.NewGuid().ToString("N")+"_test";
        var options=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options,cs.ConnectionString);
        options.ReplaceService<IModelCustomizer,GeographyReadHttpTests.GeographyReadModel>();
        await using var setup=new NuqlaDbContext(options.Options);
        var created=false;
        try
        {
            created=await setup.Database.EnsureCreatedAsync();
            Assert.True(created);
            var zone=new ServiceZone(Guid.NewGuid(),Guid.NewGuid(),"Test zone",
                [new(15,44),new(15,45),new(16,45),new(16,44)],true,10000);
            var expected=new ZonePointEvidence(new(15.4,44.2),zone.Id,zone.Version,10000);
            var key=ZoneCatalogTransaction.LockKey;
            await using(var seed=new NuqlaDbContext(options.Options))
            await using(var tx=await new EfUnitOfWork(seed).BeginAsync(key,default))
            {
                new ZoneRepository(seed).Add(zone);
                await tx.CommitAsync(default);
            }

            await using var booking=new NuqlaDbContext(options.Options);
            var guard=new ZoneEvidenceGuard(new ZoneRepository(booking),new PostgresZoneCatalogReadFence(booking));
            await Assert.ThrowsAsync<InvalidOperationException>(()=>guard.RequireCurrentAsync([expected],default));
            await using(var wrong=await new EfUnitOfWork(booking).BeginAsync("pricing:tariffs",default))
                await Assert.ThrowsAsync<InvalidOperationException>(()=>guard.RequireCurrentAsync([expected],default));

            await using(var bookingTx=await new EfUnitOfWork(booking).BeginAsync(key,default))
            {
                await guard.RequireCurrentAsync([expected],default);
                // Actual independent DB connection. NOWAIT is deterministic:
                // any INSERT/UPDATE needs this conflicting ROW EXCLUSIVE lock.
                await using var competing=new NuqlaDbContext(options.Options);
                await using var writer=await competing.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                var blocked=await Assert.ThrowsAsync<PostgresException>(()=>
                    competing.Database.ExecuteSqlRawAsync("LOCK TABLE geography.service_zones IN ROW EXCLUSIVE MODE NOWAIT"));
                Assert.Equal(PostgresErrorCodes.LockNotAvailable,blocked.SqlState);
                await writer.RollbackAsync();
                // No independent guard commit; caller transaction still active.
                Assert.NotNull(booking.Database.CurrentTransaction);
            }

            // The fence released on rollback; another writer can revise the
            // zone. The old evidence is subsequently rejected, not reused.
            await using(var update=new NuqlaDbContext(options.Options))
            await using(var tx=await new EfUnitOfWork(update).BeginAsync(key,default))
            {
                var repository=new ZoneRepository(update);
                var old=await repository.GetAsync(zone.Id,default);
                Assert.NotNull(old);
                repository.Replace(old.Revise(old.CityId,old.Name,old.Polygon,true,12000));
                await tx.CommitAsync(default);
            }
            await using(var tx=await new EfUnitOfWork(booking).BeginAsync(key,default))
            {
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>guard.RequireCurrentAsync([expected],default))).Status);
                await guard.RequireCurrentAsync([expected with {ZoneVersion=2,MultiplierBasisPoints=12000}],default);
            }

            // A newly overlapping zone also invalidates evidence although the
            // quoted row's own version did not change.
            await using(var add=new NuqlaDbContext(options.Options))
            await using(var tx=await new EfUnitOfWork(add).BeginAsync(key,default))
            {
                new ZoneRepository(add).Add(new(Guid.NewGuid(),zone.CityId,"Overlap",zone.Polygon,true,10000));
                await tx.CommitAsync(default);
            }
            await using(var tx=await new EfUnitOfWork(booking).BeginAsync(key,default))
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>guard.RequireCurrentAsync(
                    [expected with {ZoneVersion=2,MultiplierBasisPoints=12000}],default))).Status);
        }
        finally { if(created) await setup.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Guard_requires_fence_before_scan_and_validates_all_points()
    {
        var zone=new ServiceZone(Guid.NewGuid(),Guid.NewGuid(),"Test",
            [new(15,44),new(15,45),new(16,45),new(16,44)],true,10000);
        var fence=new Fence();
        var repository=new Zones(zone,fence);
        var guard=new ZoneEvidenceGuard(repository,fence);
        var a=new ZonePointEvidence(new(15.2,44.2),zone.Id,1,10000);
        var b=a with {Point=new(15.4,44.4)};
        await Assert.ThrowsAsync<ArgumentException>(()=>guard.RequireCurrentAsync([],default));
        Assert.Equal(0,fence.Calls);
        await guard.RequireCurrentAsync([a,b],default);
        Assert.Equal(1,fence.Calls);
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>guard.RequireCurrentAsync(
            [a,b with{ZoneVersion=2}],default))).Status);
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>guard.RequireCurrentAsync(
            [a,b with{Point=new(10,10)}],default))).Status);
    }
    private sealed class Fence:IZoneCatalogReadFence
    {
        public int Calls {get;private set;}
        public Task RequireAsync(CancellationToken ct) { Calls++; return Task.CompletedTask; }
    }
    private sealed class Zones(ServiceZone zone,Fence fence):IZoneRepository
    {
        public Task<IReadOnlyList<ServiceZone>> ListAsync(Guid? cityId,Guid? after,int take,CancellationToken ct)
        {
            Assert.True(fence.Calls>0);
            return Task.FromResult<IReadOnlyList<ServiceZone>>([zone]);
        }
        public Task<ServiceZone?> GetAsync(Guid id,CancellationToken ct)=>throw new NotSupportedException();
        public void Add(ServiceZone zone)=>throw new NotSupportedException();
        public void Replace(ServiceZone zone)=>throw new NotSupportedException();
    }
}
