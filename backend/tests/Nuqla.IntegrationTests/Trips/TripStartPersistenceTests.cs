using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;
using System.Security.Cryptography;

namespace Nuqla.IntegrationTests.Trips;

public sealed class TripStartPersistenceTests
{
    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [PostgresFact]
    public Task Start_code_is_owned_expiring_single_use_and_atomic_under_concurrency() => Exercise(false);

    [PostgresFact]
    public Task Exhausted_attempts_survive_new_contexts_and_expiry() => Exercise(true);

    private static async Task Exercise(bool exhaust)
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_start_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Open() => new(options.Options);
        var now = new DateTimeOffset(2026,12,15,10,0,0,TimeSpan.Zero);
        var clock = new TestClock(now.AddSeconds(5));
        var secret = RandomNumberGenerator.GetBytes(32);
        var rider = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var captain = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "captain", []);
        var foreign = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "captain", []);
        var stranger = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var tripId = Guid.NewGuid();
        TripStartService Service(NuqlaDbContext db) => new(db, clock, secret, TimeSpan.FromMinutes(1), 3);
        await using var setup = Open();
        var created = false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await DatabaseMigrator.MigrateAsync(setup);
            foreach (var actor in new[] { rider,captain,foreign,stranger })
            {
                setup.Add(new UserAccount(actor.Id, IdentityTestHost.Phone(), actor.Role, now));
                setup.Add(new LoginSession(actor.SessionId,actor.Id,Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"),now));
            }
            var zone = Guid.NewGuid();
            var category = Guid.NewGuid();
            var tariff = new FareTariff(Guid.NewGuid(),zone,category,1,100,200,60,0,30,10000,1250,now,true);
            var quote = FareCalculator.Issue(rider.Id,Guid.NewGuid(),Guid.NewGuid(),zone,category,4,1500,90,
                false,tariff,now,TimeSpan.FromMinutes(5));
            quote.BindRouteEvidence(new(zone,1,10000,zone,1,10000,1,15.35,44.2,15.4,44.3,now));
            quote.MarkConsumed(tripId,now.AddSeconds(1));
            var trip = TripLifecycle.CreateSearching(tripId,rider.Id,Guid.NewGuid(),quote);
            trip.Assign(1,captain.Id,Guid.NewGuid(),now.AddSeconds(2));
            trip.MarkArrived(2,captain.Id,now.AddSeconds(3));
            setup.AddRange(tariff, quote, trip, new FleetDutyRecord(CaptainDuty.Restore(captain.Id,
                new DutySnapshot(DutyState.Busy,2,now.AddSeconds(3),null,null,null,tripId,Guid.NewGuid()))));
            await setup.SaveChangesAsync();
            async Task<TripStartService.IssuedCode> Issue(AuthenticatedActor actor)
            {
                await using var db = Open();
                return await Service(db).IssueAsync(actor,tripId,default);
            }
            async Task<TripStartService.StartResult> Start(AuthenticatedActor actor, string value, long version = 3)
            {
                await using var db = Open();
                return await Service(db).StartAsync(actor,tripId,version,value,default);
            }
            Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>Issue(captain))).Status);
            Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(()=>Issue(stranger))).Status);
            var code = await Issue(rider);
            Assert.Equal(6,code.Code.Length);
            Assert.Equal(code.Code,(await Issue(rider)).Code);
            Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(()=>Start(foreign,code.Code))).Status);
            Assert.Equal(412,(await Assert.ThrowsAsync<AppFault>(()=>Start(captain,code.Code,2))).Status);
            static string Wrong(string value) => value == "000000" ? "000001" : "000000";
            Assert.Equal("start_code_invalid",(await Start(captain,Wrong(code.Code))).Error);
            clock.Now = code.ExpiresAt;
            Assert.Equal("start_code_expired",(await Start(captain,code.Code)).Error);
            var renewed = await Issue(rider);
            await using (var db = Open())
            {
                var row = await db.Set<TripStartChallenge>().AsNoTracking().SingleAsync();
                Assert.Equal(1,row.FailedAttempts);
                Assert.Equal(32,row.Nonce.Length);
                Assert.Equal(renewed.ExpiresAt,row.ExpiresAt);
            }
            if (exhaust)
            {
                var failures = await Task.WhenAll(Start(captain,Wrong(renewed.Code)),Start(captain,Wrong(renewed.Code)));
                Assert.All(failures,x=>Assert.Equal("start_code_invalid",x.Error));
                Assert.False((await Start(captain,renewed.Code)).Started);
                clock.Now = renewed.ExpiresAt;
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Issue(rider))).Status);
                await using var db = Open();
                Assert.Equal(3,(await db.Set<TripStartChallenge>().AsNoTracking().SingleAsync()).FailedAttempts);
                Assert.Equal(TripLifecycleStatus.Arrived,(await db.Set<TripLifecycle>().AsNoTracking().SingleAsync()).Status);
            }
            else
            {
                async Task<bool> Attempt()
                {
                    try { return (await Start(captain,renewed.Code)).Started; }
                    catch (AppFault fault) when (fault.Status == 412) { return false; }
                }
                var outcomes = await Task.WhenAll(Attempt(),Attempt());
                Assert.Single(outcomes,x=>x);
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Issue(rider))).Status);
                await using var db = Open();
                var persisted = await db.Set<TripLifecycle>().AsNoTracking().SingleAsync();
                var challenge = await db.Set<TripStartChallenge>().AsNoTracking().SingleAsync();
                Assert.Equal(TripLifecycleStatus.InProgress,persisted.Status);
                Assert.Equal(4,persisted.Version);
                Assert.Equal(clock.Now,persisted.StartedAt);
                Assert.Equal(persisted.StartedAt,challenge.ConsumedAt);
                Assert.Equal(1,challenge.FailedAttempts);
                Assert.Equal(412,(await Assert.ThrowsAsync<AppFault>(()=>Start(captain,renewed.Code))).Status);
            }
        }
        finally { if (created) await setup.Database.EnsureDeletedAsync(); }
    }
}
