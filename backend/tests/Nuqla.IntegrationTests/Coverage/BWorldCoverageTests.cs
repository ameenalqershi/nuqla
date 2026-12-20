using System.Net;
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
using Microsoft.Extensions.Hosting;
using Npgsql;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>A fully configured host on its own database for the group B coverage tests: staff of the
/// test city (one with every permission, one with none), staff of another city, a rider, a captain,
/// a zone of the test city and one started trip of that rider and captain.</summary>
internal sealed class BWorld : IAsyncDisposable
{
    private sealed class Host(Dictionary<string,string?> settings,Action<IServiceCollection>? services):WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            if(services!=null)builder.ConfigureTestServices(services);
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(c=>c.AddInMemoryCollection(settings));
            builder.UseEnvironment("Testing");
            return base.CreateHost(builder);
        }
    }

    public required DbContextOptions<NuqlaDbContext> Options { get; init; }
    public required WebApplicationFactory<Program> Factory { get; init; }
    public required Dictionary<string,HttpClient> Clients { get; init; }
    public required Dictionary<string,UserAccount> People { get; init; }
    public required string ConnectionString { get; init; }
    public required Guid City { get; init; }
    public required Guid Elsewhere { get; init; }
    public required Guid Zone { get; init; }
    public required Guid TripId { get; init; }
    public NuqlaDbContext Db() => new(Options);
    public HttpClient this[string who] => Clients[who];

    public static async Task<BWorld> CreateAsync(string name,Action<IServiceCollection>? services=null)
    {
        var raw=Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var pg=new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test",pg.Database??"",StringComparison.Ordinal);
        pg.Database="nuqla_b_"+name+"_"+Guid.NewGuid().ToString("N")[..12]+"_test";
        var builder=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(builder,pg.ConnectionString);
        await using var setup=new NuqlaDbContext(builder.Options);
        await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
        await DatabaseMigrator.MigrateAsync(setup);
        var settings=global::RouteRegistrationTests.QualificationSettings();
        settings["CashCycle:EnableReassignment"]="true";settings["CashCycle:ReassignmentPolicyId"]=Guid.NewGuid().ToString();
        settings["CashCycle:ReassignmentPolicyVersion"]="1";settings["CashCycle:MaximumReassignments"]="2";
        settings["CashCycle:ReassignmentReasons:0"]="captain_unavailable";
        global::RouteRegistrationTests.EnableDocuments(settings);global::RouteRegistrationTests.EnableJoining(settings);
        var elsewhere=Guid.NewGuid();
        settings["CashCycle:Cities:1:Id"]=elsewhere.ToString();settings["CashCycle:Cities:1:Name"]="Elsewhere";
        settings["ConnectionStrings:Nuqla"]=pg.ConnectionString;
        var city=global::RouteRegistrationTests.TestCity;
        var now=DateTimeOffset.UtcNow.AddMinutes(-30);
        var all=OperationAuthorization.AllControlPermissions();
        UserAccount Control(string n,params string[] p)
        {
            var a=new UserAccount(Guid.NewGuid(),"admin:"+n+Guid.NewGuid().ToString("N")[..6],"control",now);
            a.UpdateProfile("Staff "+n,n+Guid.NewGuid().ToString("N")[..6]+"@example.test",null);a.SetPermissions(p);return a;
        }
        UserAccount Person(string role,string n){var a=new UserAccount(Guid.NewGuid(),IdentityTestHost.Phone(),role,now);a.UpdateProfile(n,null,null);return a;}
        var people=new Dictionary<string,UserAccount>
        {
            ["owner"]=Control("owner",all),["ctl"]=Control("ctl",all),["ctl0"]=Control("none"),["far"]=Control("far",all),
            ["rider"]=Person("rider","Test rider"),["captain"]=Person("captain","Test captain"),
            ["rider2"]=Person("rider","Other rider"),["captain2"]=Person("captain","Other captain"),
        };
        setup.AddRange(people.Values);
        await StaffProvisioning.EnsureAsync(setup,people["owner"],people["owner"].Email??"owner@example.test",all,now,default);
        await setup.SaveChangesAsync();
        var staffRole=(await setup.Set<StaffRoleRecord>().SingleAsync(r=>r.Position==2)).Id;
        foreach(var (k,home) in new[]{("ctl",city),("ctl0",city),("far",elsewhere)})
            setup.Add(new StaffAssignment(people[k].Id,staffRole,home,people[k].Email!,people["owner"].Id,now));
        var zone=Guid.NewGuid();
        await using(var unit=await new EfUnitOfWork(setup).BeginAsync("b-world",default))
        {
            new ZoneRepository(setup).Add(new(zone,city,"Zone A",[new(15.2,44.1),new(15.2,44.4),new(15.5,44.4),new(15.5,44.1)],true,10_000,1));
            await unit.CommitAsync(default);
        }
        var tariff=new FareTariff(Guid.NewGuid(),zone,Guid.NewGuid(),1,100_000,0,0,0,0,10_000,1000,now,true);
        setup.Add(tariff);
        var tripId=Guid.NewGuid();
        var quote=FareCalculator.Issue(people["rider"].Id,Guid.NewGuid(),Guid.NewGuid(),zone,tariff.CategoryId,4,1500,90,false,tariff,now,TimeSpan.FromMinutes(5));
        quote.BindRouteEvidence(new(zone,1,10_000,zone,1,10_000,1,15.35,44.2,15.4,44.3,now));
        setup.Add(new FareQuotePresentation(quote,new(new(quote.PickupId,"Pickup","Pickup",15.35,44.2),
            new(quote.DestinationId,"Destination","Destination",15.4,44.3),"Economy",35,60)));
        quote.MarkConsumed(tripId,now.AddSeconds(1));
        var trip=TripLifecycle.CreateSearching(tripId,people["rider"].Id,InitialCashPolicy.MethodId,quote);
        trip.Assign(1,people["captain"].Id,Guid.NewGuid(),now.AddSeconds(2));
        trip.MarkArrived(2,people["captain"].Id,now.AddSeconds(3));trip.MarkStarted(3,people["captain"].Id,now.AddSeconds(4));
        setup.AddRange(quote,trip);
        await setup.SaveChangesAsync();
        var factory=new Host(settings,services);
        var clients=new Dictionary<string,HttpClient>();
        await using(var scope=factory.Services.CreateAsyncScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            var sessions=scope.ServiceProvider.GetRequiredService<SessionService>();
            foreach(var (k,p) in people)
            {
                var account=await db.Set<UserAccount>().SingleAsync(x=>x.Id==p.Id);
                var client=factory.CreateClient();
                client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",sessions.Create(account).AccessToken);
                clients[k]=client;
            }
            await db.SaveChangesAsync();
        }
        clients["anon"]=factory.CreateClient();
        return new BWorld{ConnectionString=pg.ConnectionString,Options=builder.Options,Factory=factory,Clients=clients,People=people,City=city,Elsewhere=elsewhere,Zone=zone,TripId=tripId};
    }

    /// <summary>Sends a request the way the apps do: a fresh idempotency key on writes, an optional version.</summary>
    public async Task<(int Status,string Body)> Send(string who,string method,string path,string? json=null,long? version=null,string? key=null)
    {
        using var request=new HttpRequestMessage(new HttpMethod(method),path);
        if(json!=null)request.Content=new StringContent(json,Encoding.UTF8,"application/json");
        if(method!="GET")request.Headers.TryAddWithoutValidation("Idempotency-Key",key??Guid.NewGuid().ToString("N"));
        if(version is {} v)request.Headers.TryAddWithoutValidation("If-Match",$"\"{v}\"");
        using var response=await Clients[who].SendAsync(request);
        return ((int)response.StatusCode,await response.Content.ReadAsStringAsync());
    }

    public async Task Expect(int status,string who,string method,string path,string? json=null,long? version=null,string? code=null)
    {
        var (s,body)=await Send(who,method,path,json,version);
        Assert.True(s==status,$"{who} {method} {path} {json}: expected {status}, got {s} {body}");
        if(code!=null)Assert.Contains($"\"code\":\"{code}\"",body);
    }

    public Task<TripLifecycle> Trip() => Read(db=>db.Set<TripLifecycle>().AsNoTracking().SingleAsync(t=>t.Id==TripId));
    public async Task<T> Read<T>(Func<NuqlaDbContext,Task<T>> read){await using var db=Db();return await read(db);}

    public async ValueTask DisposeAsync()
    {
        foreach(var c in Clients.Values)c.Dispose();
        await Factory.DisposeAsync();
        await using var db=Db();
        await db.Database.EnsureDeletedAsync();
    }
}

