using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Composition;
using Nuqla.Api.Fleet;
using Nuqla.Api.Geography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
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
public sealed class FleetLocationUpdateTests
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

        FleetLocationUpdateService Service(NuqlaDbContext db) =>
            new(Tracking(db),Fleet(db),new EfUnitOfWork(db),new PostgresFleetLocationTransaction(db));

        Task<bool> Stage(NuqlaDbContext db, AuthenticatedActor actor, LocationUpdate update) =>
            Service(db).StageAsync(actor,update,default);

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
            await DatabaseMigrator.MigrateAsync(setup);
            Assert.Empty(await setup.Database.GetPendingMigrationsAsync());
            setup.Add(new UserAccount(captain.Id, IdentityTestHost.Phone(), "captain", initial));
            setup.Add(new UserAccount(offline.Id, IdentityTestHost.Phone(), "captain", initial));
            await setup.SaveChangesAsync();
            await Tracking(setup).UpdateOwnLocationAsync(offline, Update(1, -5), default);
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
                await Assert.ThrowsAsync<InvalidOperationException>(() => Stage(db,captain,Update(1,-3)));
            }
            await Verify(0, 2, initial);

            // Two independently scoped callers racing on the same sequence:
            // only one commits both observations and presence.
            async Task<bool> Attempt()
            {
                await using var db = Open();
                try
                {
                    await Service(db).UpdateAsync(captain,Update(1,-3),default);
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
                var fault = await Assert.ThrowsAsync<AppFault>(() => Service(db).UpdateAsync(captain,Update(2,1),default));
                Assert.Equal(400, fault.Status);
            }
            await Verify(1, 3, Now.AddSeconds(-3));

            // Valid GPS can be stored for an offline captain, but cannot make them online.
            await using (var db = Open())
            {
                await Service(db).UpdateAsync(offline,Update(2),default);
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

    [PostgresFact]
    public async Task Coordinated_http_location_enforces_sessions_and_commits_presence_with_gps()
    {
        var source=Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(source));
        var cs=new NpgsqlConnectionStringBuilder(source);
        Assert.EndsWith("_test",cs.Database??"",StringComparison.Ordinal);
        cs.Database="nuqla_fleet_location_http_"+Guid.NewGuid().ToString("N")+"_test";
        var options=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options,cs.ConnectionString);
        await using var setup=new NuqlaDbContext(options.Options);
        var created=false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created=true;
            await DatabaseMigrator.MigrateAsync(setup);
            Assert.Empty(await setup.Database.GetPendingMigrationsAsync());
            var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Testing"});
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Nuqla"]=cs.ConnectionString;
            builder.AddNuqla();
            builder.Services.AddGeographyTracking(new(TimeSpan.FromMinutes(2),TimeSpan.Zero,100));
            builder.Services.AddFleetCatalog();
            // Fail closed if the GPS path unexpectedly consults approval evidence.
            // This test does not qualify the missing production review authority.
            builder.Services.AddScoped<IFleetEligibilitySource,UnusedEligibility>();
            builder.Services.AddScoped<FleetDispatchService>();
            builder.Services.AddCoordinatedFleetLocationUpdates();
            await using var app=builder.Build();
            app.UseExceptionHandler();
            app.UseRouting();
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();
            app.MapCoordinatedFleetLocationUpdates();
            await app.StartAsync();
            var initial=DateTimeOffset.UtcNow.AddSeconds(-10);
            initial=new DateTimeOffset(initial.Ticks-initial.Ticks%10,TimeSpan.Zero);
            async Task<Session> Seed(string role,bool online=false)
            {
                await using var scope=app.Services.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var account=new UserAccount(Guid.NewGuid(),IdentityTestHost.Phone(),role,initial);
                db.Add(account);
                if(online)
                {
                    var duty=new CaptainDuty(account.Id);
                    duty.GoOnline(1,true,new FleetVehicle(Guid.NewGuid(),account.Id,Guid.NewGuid(),4,VehicleApproval.Approved),initial);
                    db.Add(new FleetDutyRecord(duty));
                }
                var session=scope.ServiceProvider.GetRequiredService<SessionService>().Create(account);
                await db.SaveChangesAsync();
                return session;
            }
            var captain=await Seed("captain",true);
            var offline=await Seed("captain");
            var rider=await Seed("rider");
            using var client=app.GetTestClient();
            var now=DateTimeOffset.UtcNow.AddSeconds(-1);
            now=new DateTimeOffset(now.Ticks-now.Ticks%10,TimeSpan.Zero);
            var update=new LocationUpdate(new(15.35,44.2),now,10,1);
            async Task<HttpStatusCode> Send(string? token,LocationUpdate body)
            {
                using var request=new HttpRequestMessage(HttpMethod.Post,"/api/v1/captains/me/location");
                if(token is not null)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
                request.Content=JsonContent.Create(body);
                using var response=await client.SendAsync(request);
                return response.StatusCode;
            }
            Assert.Equal(HttpStatusCode.Unauthorized,await Send(null,update));
            Assert.Equal(HttpStatusCode.Forbidden,await Send(rider.AccessToken,update));
            var race=await Task.WhenAll(Send(captain.AccessToken,update),Send(captain.AccessToken,update));
            Assert.Single(race,x=>x==HttpStatusCode.NoContent);
            Assert.Single(race,x=>x==HttpStatusCode.Conflict);
            Assert.Equal(HttpStatusCode.BadRequest,await Send(captain.AccessToken,
                update with{Sequence=2,RecordedAt=now.AddMinutes(-3)}));
            Assert.Equal(HttpStatusCode.NoContent,await Send(offline.AccessToken,update));
            await using(var scope=app.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<SessionService>().LogoutAsync(captain.AccessToken,default);
            Assert.Equal(HttpStatusCode.Unauthorized,await Send(captain.AccessToken,update with{Sequence=2}));
            await using var verify=new NuqlaDbContext(options.Options);
            var tracking=new TrackingRepository(verify);
            var duties=new EfFleetDutyStore(verify);
            Assert.Equal(1,(await tracking.GetLatestAsync(captain.ActorId,default))!.Sequence);
            var online=(await duties.ReadAsync(captain.ActorId,default)).Snapshot;
            Assert.Equal(DutyState.Online,online.State);
            Assert.Equal(3,online.Version);
            Assert.Equal(now,online.LastHeartbeat);
            Assert.NotNull(await tracking.GetLatestAsync(offline.ActorId,default));
            var idle=(await duties.ReadAsync(offline.ActorId,default)).Snapshot;
            Assert.Equal(DutyState.Offline,idle.State);
            Assert.Null(idle.LastHeartbeat);
            Assert.Null(await tracking.GetLatestAsync(rider.ActorId,default));
        }
        finally {if(created)await setup.Database.EnsureDeletedAsync();}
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
