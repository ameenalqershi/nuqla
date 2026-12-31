using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Fleet;
using Nuqla.Domain.Fleet;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Fleet;

public sealed class DutyHistoryPersistenceTests
{
    [PostgresFact]
    public async Task Migration_baselines_existing_duty_and_captures_only_committed_server_observations()
    {
        var raw=Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs=new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test",cs.Database??"",StringComparison.Ordinal);
        cs.Database="nuqla_duty_history_"+Guid.NewGuid().ToString("N")+"_test";
        var options=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options,cs.ConnectionString);
        NuqlaDbContext Open()=>new(options.Options);
        await using var db=Open();
        var created=false;
        try
        {
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created=true;
            var previous=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_FareQuotePresentationStorage",StringComparison.Ordinal));
            await db.GetService<IMigrator>().MigrateAsync(previous);
            var captain=Guid.NewGuid();
            var car=new FleetVehicle(Guid.NewGuid(),captain,Guid.NewGuid(),4,VehicleApproval.Approved);
            var initial=new CaptainDuty(captain);
            var now=DateTimeOffset.UtcNow.AddMinutes(-10);
            initial.GoOnline(1,true,car,now);
            // The row as the server of that schema stored it, without the columns added since.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO fleet.captain_duty ("CaptainId","State","Version","LastHeartbeat","VehicleId")
                VALUES ({captain},{initial.Snapshot.State.ToString()},{initial.Snapshot.Version},{initial.Snapshot.LastHeartbeat!.Value.ToUniversalTime()},{car.Id})
                """);
            var earliest=DateTimeOffset.UtcNow;
            await DatabaseMigrator.MigrateAsync(db);
            db.ChangeTracker.Clear();
            var baseline=await db.Set<DutyObservation>().AsNoTracking().SingleAsync();
            Assert.True(baseline.Baseline);
            Assert.Equal(2,baseline.Version);
            Assert.Equal(DutyState.Online,baseline.State);
            Assert.True(baseline.ObservedAt>=earliest.AddMilliseconds(-1));
            Assert.Equal(captain,baseline.CaptainId);
            Assert.Equal((2,2),await db.Set<FleetDutyRecord>().AsNoTracking().Select(d=>new ValueTuple<long,long>(d.Version,d.ChangedVersion)).SingleAsync());
            // Old heartbeat is stale; migration cannot invent earlier hours.
            var reader=new DutyHistoryReader(db,TimeProvider.System);
            var before=await reader.ReadAsync(captain,now.AddMinutes(-1),DateTimeOffset.UtcNow,TimeSpan.FromMinutes(1),default);
            Assert.False(before.FullWindowKnown);
            Assert.Equal(baseline.ObservedAt,before.KnownFrom);
            Assert.Equal(0,before.ObservedOnlineSeconds);
            var unknown=await reader.ReadAsync(Guid.NewGuid(),now,DateTimeOffset.UtcNow,TimeSpan.FromMinutes(1),default);
            Assert.Null(unknown.KnownFrom);
            async Task Stage(Action<CaptainDuty> action,bool commit)
            {
                await using var scoped=Open();
                await using var tx=await new EfUnitOfWork(scoped).BeginAsync(FleetTransaction.LockKey,default);
                var store=new EfFleetDutyStore(scoped);
                var duty=await store.LoadAsync(captain,default);
                var version=duty.Snapshot.Version;
                action(duty);
                await store.StageAsync(duty,version,default);
                await scoped.SaveChangesAsync();
                if(commit)await tx.CommitAsync(default);
            }
            await Stage(d=>d.Heartbeat(2,DateTimeOffset.UtcNow),false);
            Assert.Single(await db.Set<DutyObservation>().AsNoTracking().ToListAsync());
            await Stage(d=>d.Heartbeat(2,DateTimeOffset.UtcNow),true);
            var heartbeat=await db.Set<DutyObservation>().AsNoTracking().SingleAsync(x=>x.Version==3);
            Assert.False(heartbeat.Baseline);
            Assert.Equal(DutyState.Online,heartbeat.State);
            Assert.NotNull(heartbeat.LastHeartbeat);
            // SetHomeward changes the aggregate version but not duty/heartbeat;
            // history records actual observations, not unrelated changes.
            await Stage(d=>d.SetHomeward(3,null,DateTimeOffset.UtcNow),true);
            Assert.Equal(2,await db.Set<DutyObservation>().CountAsync());
            await Task.Delay(1100);
            await Stage(d=>d.StartBreak(4,DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.AddMinutes(2),BreakResume.Manual),true);
            var pause=await db.Set<DutyObservation>().AsNoTracking().SingleAsync(x=>x.Version==5);
            Assert.Equal(DutyState.Break,pause.State);
            var covered=await reader.ReadAsync(captain,baseline.ObservedAt,DateTimeOffset.UtcNow,TimeSpan.FromMinutes(1),default);
            Assert.True(covered.FullWindowKnown);
            var expected=(decimal)(pause.ObservedAt-heartbeat.ObservedAt).TotalSeconds;
            Assert.InRange(covered.ObservedOnlineSeconds,Math.Max(0,expected-0.000001m),expected+0.000001m);
            // The captains report counts the same seconds for the whole fleet in one query.
            db.Add(new Nuqla.Domain.Identity.UserAccount(captain,"+967700000001","captain",now));
            // The source reads only for a stored staff member with a live session, the permission and an assignment.
            string[] permissions=["adm-01.getCaptainReport"];
            var staff=new Nuqla.Domain.Identity.UserAccount(Guid.NewGuid(),"admin:duty","control",now);
            staff.SetPermissions(permissions);
            var role=new Nuqla.Domain.Authorization.StaffRoleRecord(Guid.NewGuid(),1,"Reports","Reports",false,permissions);
            db.AddRange(staff,role);
            await db.SaveChangesAsync();
            var session=new Nuqla.Domain.Identity.LoginSession(Guid.NewGuid(),staff.Id,Guid.NewGuid(),new string('a',64),new string('b',64),DateTimeOffset.UtcNow);
            db.AddRange(session,new Nuqla.Domain.Authorization.StaffAssignment(staff.Id,role.Id,null,"duty@example.test",null,now));
            await db.SaveChangesAsync();
            var actor=new Nuqla.Application.Identity.AuthenticatedActor(staff.Id,session.Id,"control",permissions);
            var report=await new Nuqla.Infrastructure.Reporting.LiveReportSource(db,TimeProvider.System,
                new(TimeZoneInfo.Utc,TimeSpan.FromMinutes(1)),null!,new Nuqla.Infrastructure.Reporting.ReportIdentityAuthority(db,TimeProvider.System)).CaptainsAsync(actor,
                new("captains",baseline.ObservedAt,DateTimeOffset.UtcNow.AddMinutes(1)),default);
            Assert.Equal((1,1),(report!.Facts.Active,report.Facts.OnlineObserved));
            Assert.Equal((long)covered.ObservedOnlineSeconds,report.Facts.OnlineSecondsSum);
            Assert.True(report.Facts.OnlineSecondsSum>=1);
            var tamper=await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlRawAsync(
                "UPDATE fleet.duty_observations SET \"State\" = 'Busy'"));
            Assert.Equal(PostgresErrorCodes.CheckViolation,tamper.SqlState);
            await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlRawAsync("DELETE FROM fleet.duty_observations"));
            await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlRawAsync("TRUNCATE fleet.duty_observations"));
            await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO fleet.duty_observations ("CaptainId","Version","State","ObservedAt","LastHeartbeat","Baseline")
                VALUES ({captain},999,'Offline',clock_timestamp(),NULL,false)
                """));
            Assert.Equal(3,await db.Set<DutyObservation>().CountAsync());
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.False(db.Database.HasPendingModelChanges());
            // Persisted observed history must not silently disappear on rollback.
            await Assert.ThrowsAsync<PostgresException>(()=>db.GetService<IMigrator>().MigrateAsync(previous));
        }
        finally{if(created)await db.Database.EnsureDeletedAsync();}
    }
}
