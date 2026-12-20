using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Nuqla.Application.Identity;
using Nuqla.Api.Http;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>The real Program host on its own database with a test clock, for the round-two state and
/// ownership tests. One rider owns four trips, one in each state a captain can act from: assigned (captain3),
/// arrived (captain, whose duty is busy with it), in progress (captain2) and completed (captain). A second
/// rider owns nothing. Reported no-show is on with a 120 second wait. Fixture people are invented.</summary>
internal sealed class C2TripWorld : IAsyncDisposable
{
    private sealed class Host(Dictionary<string,string?> settings,TestClock clock):WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)=>builder.ConfigureTestServices(s=>
        {
            s.RemoveAll<TimeProvider>();s.AddSingleton<TimeProvider>(clock);
        });
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(c=>c.AddInMemoryCollection(settings));
            builder.UseEnvironment("Testing");
            return base.CreateHost(builder);
        }
    }

    public const int NoShowWaitSeconds=120;
    public required TestClock Clock { get; init; }
    public required DbContextOptions<NuqlaDbContext> Options { get; init; }
    public required WebApplicationFactory<Program> Factory { get; init; }
    public required Dictionary<string,HttpClient> Clients { get; init; }
    public required Dictionary<string,UserAccount> People { get; init; }
    public required Guid Assigned { get; init; }
    public required Guid Arrived { get; init; }
    public required Guid Started { get; init; }
    public required Guid Completed { get; init; }
    public NuqlaDbContext Db() => new(Options);

    public static async Task<C2TripWorld> CreateAsync(string name)
    {
        var pg=new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test",pg.Database??"",StringComparison.Ordinal);
        pg.Database="nuqla_c2_"+name+"_"+Guid.NewGuid().ToString("N")[..12]+"_test";
        var builder=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(builder,pg.ConnectionString);
        var clock=new TestClock{Now=new DateTimeOffset(DateTimeOffset.UtcNow.UtcTicks/TimeSpan.TicksPerSecond*TimeSpan.TicksPerSecond,TimeSpan.Zero)};
        var start=clock.Now.AddMinutes(-30);
        var settings=global::RouteRegistrationTests.QualificationSettings();
        settings["CashCycle:EnableReassignment"]="true";settings["CashCycle:ReassignmentPolicyId"]=Guid.NewGuid().ToString();
        settings["CashCycle:ReassignmentPolicyVersion"]="1";settings["CashCycle:MaximumReassignments"]="2";
        settings["CashCycle:ReassignmentReasons:0"]="captain_unavailable";
        settings["CashCycle:EnableReportedNoShow"]="true";settings["CashCycle:NoShowPolicyId"]=Guid.NewGuid().ToString();
        settings["CashCycle:NoShowPolicyVersion"]="1";settings["CashCycle:NoShowMinimumWaitSeconds"]=NoShowWaitSeconds.ToString();
        global::RouteRegistrationTests.EnableDocuments(settings);global::RouteRegistrationTests.EnableJoining(settings);
        settings["ConnectionStrings:Nuqla"]=pg.ConnectionString;
        var city=global::RouteRegistrationTests.TestCity;
        var all=OperationAuthorization.AllControlPermissions();
        UserAccount Person(string role,string n){var a=new UserAccount(Guid.NewGuid(),IdentityTestHost.Phone(),role,start);a.UpdateProfile(n,null,null);return a;}
        var owner=new UserAccount(Guid.NewGuid(),"admin:c2owner"+Guid.NewGuid().ToString("N")[..6],"control",start);
        owner.UpdateProfile("Staff owner","c2owner@example.test",null);owner.SetPermissions(all);
        var people=new Dictionary<string,UserAccount>
        {
            ["owner"]=owner,
            ["rider"]=Person("rider","Test rider"),["captain"]=Person("captain","Test captain"),
            ["rider2"]=Person("rider","Other rider"),["captain2"]=Person("captain","Other captain"),
            ["captain3"]=Person("captain","Third captain"),
        };
        var ids=new Dictionary<string,Guid>();
        await using(var setup=new NuqlaDbContext(builder.Options))
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            await DatabaseMigrator.MigrateAsync(setup);
            setup.AddRange(people.Values);
            await StaffProvisioning.EnsureAsync(setup,owner,"c2owner@example.test",all,start,default);
            await setup.SaveChangesAsync();
            var zone=Guid.NewGuid();
            await using(var unit=await new EfUnitOfWork(setup).BeginAsync("c2-world",default))
            {
                new ZoneRepository(setup).Add(new(zone,city,"Zone A",[new(15.2,44.1),new(15.2,44.4),new(15.5,44.4),new(15.5,44.1)],true,10_000,1));
                await unit.CommitAsync(default);
            }
            var category=new FleetCategory(Guid.NewGuid(),"Economy",4,true,null);
            var vehicle=new RegisteredVehicle(Guid.NewGuid(),people["captain"].Id,category,"Make","Model","T-0001","White",4,2020);
            vehicle.Review(1,true,category,true);
            var tariff=new FareTariff(Guid.NewGuid(),zone,category.Id,1,100_000,0,0,0,0,10_000,1000,start,true);
            setup.AddRange(category,vehicle,tariff);
            // A captain holds one active trip at a time (IX_trips_CaptainId), so the active trips are spread.
            var owners=new Dictionary<string,Guid>{["assigned"]=people["captain3"].Id,["arrived"]=people["captain"].Id,
                ["started"]=people["captain2"].Id,["completed"]=people["captain"].Id};
            var step=0;
            foreach(var state in new[]{"assigned","arrived","started","completed"})
            {
                var at=start.AddMinutes(++step);var id=Guid.NewGuid();ids[state]=id;
                var quote=FareCalculator.Issue(people["rider"].Id,Guid.NewGuid(),Guid.NewGuid(),zone,category.Id,4,1500,90,false,tariff,at,TimeSpan.FromMinutes(5));
                quote.BindRouteEvidence(new(zone,1,10_000,zone,1,10_000,1,15.35,44.2,15.4,44.3,at));
                setup.Add(new FareQuotePresentation(quote,new(new(quote.PickupId,"Pickup","Pickup",15.35,44.2),
                    new(quote.DestinationId,"Destination","Destination",15.4,44.3),"Economy",35,60)));
                quote.MarkConsumed(id,at.AddSeconds(1));
                var trip=TripLifecycle.CreateSearching(id,people["rider"].Id,InitialCashPolicy.MethodId,quote);
                var captain=owners[state];
                trip.Assign(1,captain,Guid.NewGuid(),at.AddSeconds(2));
                if(state!="assigned")trip.MarkArrived(2,captain,state=="arrived"?clock.Now:at.AddSeconds(3));
                if(state is "started" or "completed")trip.MarkStarted(3,captain,at.AddSeconds(4));
                if(state=="completed")trip.MarkCompleted(4,captain,new(id,4,Guid.NewGuid(),Guid.NewGuid(),2500,60,false,at.AddSeconds(94)),tariff,at.AddSeconds(94));
                setup.AddRange(quote,trip);
            }
            // The captain is busy with the arrived trip, as dispatch would have left him.
            setup.Add(new FleetDutyRecord(CaptainDuty.Restore(people["captain"].Id,new DutySnapshot(DutyState.Busy,1,clock.Now,null,null,null,ids["arrived"],vehicle.Id))));
            await setup.SaveChangesAsync();
        }
        var factory=new Host(settings,clock);
        var clients=new Dictionary<string,HttpClient>();
        await using(var scope=factory.Services.CreateAsyncScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            var sessions=scope.ServiceProvider.GetRequiredService<SessionService>();
            foreach(var (k,p) in people)
            {
                var client=factory.CreateClient();
                client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",
                    sessions.Create(await db.Set<UserAccount>().SingleAsync(x=>x.Id==p.Id)).AccessToken);
                clients[k]=client;
            }
            await db.SaveChangesAsync();
        }
        clients["anon"]=factory.CreateClient();
        return new C2TripWorld{Clock=clock,Options=builder.Options,Factory=factory,Clients=clients,People=people,
            Assigned=ids["assigned"],Arrived=ids["arrived"],Started=ids["started"],Completed=ids["completed"]};
    }

    public async Task<(int Status,string Body)> Send(string who,string method,string path,string? json=null,long? version=null,string? key=null)
    {
        using var request=new HttpRequestMessage(new HttpMethod(method),path);
        if(json!=null)request.Content=new StringContent(json,Encoding.UTF8,"application/json");
        if(method!="GET")request.Headers.TryAddWithoutValidation("Idempotency-Key",key??Guid.NewGuid().ToString("N"));
        if(version is {} v)request.Headers.TryAddWithoutValidation("If-Match",$"\"{v}\"");
        using var response=await Clients[who].SendAsync(request);
        return ((int)response.StatusCode,await response.Content.ReadAsStringAsync());
    }

    public async Task<string> Expect(int status,string who,string method,string path,string? json=null,long? version=null,string? code=null,string? key=null)
    {
        var (s,body)=await Send(who,method,path,json,version,key);
        Assert.True(s==status,$"{who} {method} {path} {json}: expected {status}, got {s} {body}");
        if(code!=null)Assert.True(body.Contains($"\"code\":\"{code}\"",StringComparison.Ordinal),$"{who} {method} {path}: expected code {code}, got {body}");
        return body;
    }

    /// <summary>One trip's state, version and captain, read straight from the database.</summary>
    public async Task<(TripLifecycleStatus Status,long Version,Guid? Captain)> State(Guid trip)
    {
        await using var db=Db();
        var t=await db.Set<TripLifecycle>().AsNoTracking().SingleAsync(x=>x.Id==trip);
        return (t.Status,t.Version,t.CaptainId);
    }

    public async Task<T> Read<T>(Func<NuqlaDbContext,Task<T>> read){await using var db=Db();return await read(db);}

    /// <summary>Records the captain's latest GPS fix at the trip's pickup point, now, as the phone would.</summary>
    public async Task AtPickup(string who)
    {
        await using var db=Db();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(Nuqla.Application.Fleet.FleetTransaction.LockKey,default);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({Nuqla.Application.Geography.TrackingTransaction.LockKey(People[who].Id)}, 0))");
        await new TrackingRepository(db).StoreLatestAsync(People[who].Id,new(new(15.35,44.2),Clock.Now,5,1),default);
        await tx.CommitAsync(default);
    }

    public async Task Suspend(string who)
    {
        await using var db=Db();
        var a=await db.Set<UserAccount>().SingleAsync(x=>x.Id==People[who].Id);
        a.Suspend();await db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        foreach(var c in Clients.Values)c.Dispose();
        await Factory.DisposeAsync();
        await using var db=Db();
        await db.Database.EnsureDeletedAsync();
    }
}
