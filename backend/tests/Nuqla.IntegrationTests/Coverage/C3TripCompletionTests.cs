using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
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
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Round three world: the real Program host on its own database with a test clock and a tariff
/// that charges for distance and time, so the meter decides the fare. One rider, one captain with an
/// approved vehicle, one trip assigned to him (version 2) and his duty busy with it. Pickup and destination
/// are about 1.1 km apart. Every step after that (GPS, arrive, start, complete) goes over HTTP.
/// Meter policy (QualificationSettings): gap 30 s, accuracy 10 m, speed 50 m/s, endpoint radius 100 m.
/// Fixture people are invented.</summary>
internal sealed class C3TripWorld : IAsyncDisposable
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
    // Tariff: 5000 base + 1000 per km + 600 per minute, 10 % commission, no minimum.
    public const long BaseFare=5000,PerKilometer=1000,PerMinute=600;public const int CommissionBasisPoints=1000;
    public static readonly GeoCoordinate Pickup=new(15.35,44.2),Destination=new(15.36,44.2);
    public required TestClock Clock { get; init; }
    public required DbContextOptions<NuqlaDbContext> Options { get; init; }
    public required WebApplicationFactory<Program> Factory { get; init; }
    public required Dictionary<string,HttpClient> Clients { get; init; }
    public required Dictionary<string,UserAccount> People { get; init; }
    public required Guid Trip { get; init; }
    public required FareTariff Tariff { get; init; }
    private long sequence;
    public NuqlaDbContext Db() => new(Options);

    public static async Task<C3TripWorld> CreateAsync(string name)
    {
        var pg=new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test",pg.Database??"",StringComparison.Ordinal);
        pg.Database="nuqla_c3_"+name+"_"+Guid.NewGuid().ToString("N")[..12]+"_test";
        var builder=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(builder,pg.ConnectionString);
        var clock=new TestClock{Now=new DateTimeOffset(DateTimeOffset.UtcNow.UtcTicks/TimeSpan.TicksPerSecond*TimeSpan.TicksPerSecond,TimeSpan.Zero)};
        var start=clock.Now.AddMinutes(-30);
        var settings=global::RouteRegistrationTests.QualificationSettings();
        settings["CashCycle:EnableReportedNoShow"]="true";settings["CashCycle:NoShowPolicyId"]=Guid.NewGuid().ToString();
        settings["CashCycle:NoShowPolicyVersion"]="1";settings["CashCycle:NoShowMinimumWaitSeconds"]=NoShowWaitSeconds.ToString(CultureInfo.InvariantCulture);
        global::RouteRegistrationTests.EnableDocuments(settings);global::RouteRegistrationTests.EnableJoining(settings);
        settings["ConnectionStrings:Nuqla"]=pg.ConnectionString;
        var city=global::RouteRegistrationTests.TestCity;
        UserAccount Person(string role,string n){var a=new UserAccount(Guid.NewGuid(),IdentityTestHost.Phone(),role,start);a.UpdateProfile(n,null,null);return a;}
        var people=new Dictionary<string,UserAccount>
        {
            ["rider"]=Person("rider","Test rider"),["captain"]=Person("captain","Test captain"),["rider2"]=Person("rider","Other rider"),
        };
        var trip=Guid.NewGuid();
        FareTariff tariff;
        await using(var setup=new NuqlaDbContext(builder.Options))
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            await DatabaseMigrator.MigrateAsync(setup);
            setup.AddRange(people.Values);
            await setup.SaveChangesAsync();
            var zone=Guid.NewGuid();
            await using(var unit=await new EfUnitOfWork(setup).BeginAsync("c3-world",default))
            {
                new ZoneRepository(setup).Add(new(zone,city,"Zone A",[new(15.2,44.1),new(15.2,44.4),new(15.5,44.4),new(15.5,44.1)],true,10_000,1));
                await unit.CommitAsync(default);
            }
            var category=new FleetCategory(Guid.NewGuid(),"Economy",4,true,null);
            var vehicle=new RegisteredVehicle(Guid.NewGuid(),people["captain"].Id,category,"Make","Model","T-0003","White",4,2020);
            vehicle.Review(1,true,category,true);
            tariff=new FareTariff(Guid.NewGuid(),zone,category.Id,1,BaseFare,PerKilometer,PerMinute,0,0,10_000,CommissionBasisPoints,start,true);
            setup.AddRange(category,vehicle,tariff);
            var at=start.AddMinutes(1);
            var quote=FareCalculator.Issue(people["rider"].Id,Guid.NewGuid(),Guid.NewGuid(),zone,category.Id,4,1100,120,false,tariff,at,TimeSpan.FromMinutes(5));
            quote.BindRouteEvidence(new(zone,1,10_000,zone,1,10_000,1,Pickup.Latitude,Pickup.Longitude,Destination.Latitude,Destination.Longitude,at));
            setup.Add(new FareQuotePresentation(quote,new(new(quote.PickupId,"Pickup","Pickup",Pickup.Latitude,Pickup.Longitude),
                new(quote.DestinationId,"Destination","Destination",Destination.Latitude,Destination.Longitude),"Economy",35,60)));
            quote.MarkConsumed(trip,at.AddSeconds(1));
            var lifecycle=TripLifecycle.CreateSearching(trip,people["rider"].Id,InitialCashPolicy.MethodId,quote);
            lifecycle.Assign(1,people["captain"].Id,Guid.NewGuid(),at.AddSeconds(2));
            setup.AddRange(quote,lifecycle);
            setup.Add(new FleetDutyRecord(CaptainDuty.Restore(people["captain"].Id,new DutySnapshot(DutyState.Busy,1,clock.Now,null,null,null,trip,vehicle.Id))));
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
        return new C3TripWorld{Clock=clock,Options=builder.Options,Factory=factory,Clients=clients,People=people,Trip=trip,Tariff=tariff};
    }

    public string T => $"/api/v1/trips/{Trip}";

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

    /// <summary>The captain's phone sends one GPS fix, recorded now, with the next sequence number.</summary>
    public Task<(int Status,string Body)> Fix(GeoCoordinate at,double accuracy=2)=>Send("captain","POST","/api/v1/captains/me/location",
        "{\"point\":{\"latitude\":"+at.Latitude.ToString("R",CultureInfo.InvariantCulture)+",\"longitude\":"+at.Longitude.ToString("R",CultureInfo.InvariantCulture)+
        "},\"recordedAt\":\""+Clock.Now.ToString("O",CultureInfo.InvariantCulture)+"\",\"accuracyMeters\":"+accuracy.ToString("R",CultureInfo.InvariantCulture)+
        ",\"sequence\":"+(++sequence)+"}");
    public async Task FixOk(GeoCoordinate at,double accuracy=2){var (s,b)=await Fix(at,accuracy);Assert.True(s==204,$"location: {s} {b}");}

    public static GeoCoordinate Between(double f)=>new(Pickup.Latitude+(Destination.Latitude-Pickup.Latitude)*f,Pickup.Longitude+(Destination.Longitude-Pickup.Longitude)*f);

    public const string Arrive="{\"action\":\"arrive\"}",Complete="{\"action\":\"complete\"}",NoShow="{\"action\":\"noShow\"}";

    /// <summary>Arrive at the pickup (version 2 to 3) over HTTP.</summary>
    public async Task ArriveAsync()
    {
        await FixOk(Pickup);
        await Expect(200,"captain","POST",T+"/actions",Arrive,2);
    }

    /// <summary>Arrive, then start with the rider's code (version 3 to 4) at a fresh pickup fix: the meter opens.</summary>
    public async Task StartAsync()
    {
        await ArriveAsync();
        Clock.Now=Clock.Now.AddSeconds(5);
        await FixOk(Pickup);
        var code=JsonDocument.Parse(await Expect(200,"rider","GET",T+"/start-code")).RootElement.GetProperty("code").GetString()!;
        await Expect(200,"captain","POST",T+"/actions","{\"action\":\"start\",\"startCode\":\""+code+"\"}",3);
    }

    /// <summary>Drives from the pickup to the destination in four 20-second legs, one fix per leg.</summary>
    public async Task DriveAsync()
    {
        foreach(var f in new[]{0.25,0.5,0.75,1.0})
        {
            Clock.Now=Clock.Now.AddSeconds(20);
            await FixOk(Between(f));
        }
    }

    /// <summary>What the meter must have measured for the fixes DriveAsync sent (accuracy 2 m each): the
    /// sum of each leg's great-circle distance less both accuracies, floored to millimetres.</summary>
    public static long ExpectedMillimeters()
    {
        long mm=0;var points=new[]{0.0,0.25,0.5,0.75,1.0}.Select(Between).ToArray();
        for(var i=1;i<points.Length;i++)mm+=(long)Math.Floor(Math.Max(0,points[i-1].DistanceMetersTo(points[i])-4)*1000);
        return mm;
    }

    public static (long Fare,long Commission) ExpectedFare(long meters,int seconds)
    {
        // FareCalculator: (base*60000 + perKm*m*60 + perMin*s*1000) / 60000, half up; commission half up.
        var unrounded=BaseFare*60_000+PerKilometer*meters*60+PerMinute*(long)seconds*1000;
        var fare=unrounded/60_000+((unrounded%60_000)*2>=60_000?1:0);
        var c=fare*CommissionBasisPoints;
        return (fare,c/10_000+((c%10_000)*2>=10_000?1:0));
    }

    public async Task<TripLifecycle> Lifecycle(){await using var db=Db();return await db.Set<TripLifecycle>().AsNoTracking().SingleAsync(x=>x.Id==Trip);}
    public async Task<T> Read<T>(Func<NuqlaDbContext,Task<T>> read){await using var db=Db();return await read(db);}
    public async Task<TripMeter?> Meter(){await using var db=Db();return await db.Set<TripMeter>().AsNoTracking().SingleOrDefaultAsync(m=>m.TripId==Trip);}

    public async ValueTask DisposeAsync()
    {
        foreach(var c in Clients.Values)c.Dispose();
        await Factory.DisposeAsync();
        await using var db=Db();
        await db.Database.EnsureDeletedAsync();
    }
}

/// <summary>Round three, the end of a trip with the real meter: arrival only near the pickup, the no-show
/// after the wait, completion priced from the GPS meter, and how a gap or a jump in the fixes is handled
/// (since round five: a plausible gap is bridged, a jump falls back to the booked estimate).
/// Every effect is read back from the database and the API.</summary>
public sealed class C3TripCompletionTests
{
    [PostgresFact]
    public async Task Arrive_is_refused_away_from_the_pickup_or_on_a_stale_fix_and_succeeds_once_near_it()
    {
        await using var w=await C3TripWorld.CreateAsync("arrive");
        // About 550 m away: the arrival authority refuses (arrival radius 100 m).
        await w.FixOk(C3TripWorld.Between(0.5));
        await w.Expect(403,"captain","POST",w.T+"/actions",C3TripWorld.Arrive,2,"forbidden");
        // At the pickup but the fix is 31 s old (location maximum age 30 s): refused.
        await w.FixOk(C3TripWorld.Pickup);
        w.Clock.Now=w.Clock.Now.AddSeconds(31);
        var (stale,_)=await w.Send("captain","POST",w.T+"/actions",C3TripWorld.Arrive,2);
        Assert.NotEqual(200,stale);
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Assigned,2L,(DateTimeOffset?)null),(t.Status,t.Version,t.ArrivedAt));
        // 40 m from the pickup with 5 m accuracy, fresh: arrives once; a replay with the key does not move it again.
        await w.FixOk(new(C3TripWorld.Pickup.Latitude+0.00036,C3TripWorld.Pickup.Longitude),5);
        var key=Guid.NewGuid().ToString("N");
        Assert.Contains("\"status\":\"arrived\"",await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Arrive,2,key:key));
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Arrive,2,key:key);
        await w.Expect(412,"captain","POST",w.T+"/actions",C3TripWorld.Arrive,2,"version_conflict");
        t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Arrived,3L,(DateTimeOffset?)w.Clock.Now),(t.Status,t.Version,t.ArrivedAt));
    }

    /// <summary>TripNoShowService is documented as a "zero-fee release": the no-show charges nothing.
    /// The no-show fee is therefore exactly zero: no fare, no payment, no cancellation fee.</summary>
    [PostgresFact]
    public async Task A_no_show_after_the_wait_succeeds_once_charges_no_fee_and_frees_the_captain()
    {
        await using var w=await C3TripWorld.CreateAsync("noshow");
        await w.ArriveAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(C3TripWorld.NoShowWaitSeconds);
        // A fresh fix taken after the wait, at the pickup, is required.
        await w.FixOk(C3TripWorld.Pickup);
        var key=Guid.NewGuid().ToString("N");
        var first=await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.NoShow,3,key:key);
        Assert.Contains("\"status\":\"noShow\"",first);
        var replay=await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.NoShow,3,key:key);
        Assert.Equal(first,replay);
        await w.Expect(412,"captain","POST",w.T+"/actions",C3TripWorld.NoShow,3,"version_conflict");
        await w.Expect(409,"captain","POST",w.T+"/actions",C3TripWorld.NoShow,4,"state_conflict");

        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.NoShow,4L),(t.Status,t.Version));
        Assert.Null(t.FinalFareMinor);Assert.Null(t.FinalCommissionMinor);Assert.Null(t.CashConfirmedAt);
        Assert.Equal(0,await w.Read(db=>db.Set<PaymentOperation>().CountAsync(p=>p.TripId==w.Trip)));
        Assert.Equal(0,await w.Read(db=>db.Set<TripCancellationQuote>().CountAsync()));
        Assert.Equal(0,await w.Read(db=>db.Set<TripMeter>().CountAsync()));
        // Nothing to collect: no receipt, no financial summary, no cash confirmation, no earnings.
        await w.Expect(409,"rider","GET",w.T+"/receipt",code:"state_conflict");
        await w.Expect(409,"captain","GET",w.T+"/financial-summary",code:"state_conflict");
        await w.Expect(409,"captain","POST",w.T+"/cash-confirmation",version:4,code:"state_conflict");
        var earnings=JsonDocument.Parse(await w.Expect(200,"captain","GET","/api/v1/earnings")).RootElement;
        Assert.Equal(0,earnings.GetProperty("trips").GetInt32());
        Assert.Equal(0,earnings.GetProperty("gross").GetProperty("minorUnits").GetInt64());
        // The captain's duty no longer holds the trip.
        var duty=await w.Read(db=>db.Set<FleetDutyRecord>().AsNoTracking().SingleAsync(d=>d.CaptainId==w.People["captain"].Id));
        Assert.NotEqual(w.Trip,duty.AssignedTrip);
    }

    [PostgresFact]
    public async Task Completion_prices_the_trip_from_the_gps_meter_and_the_rider_sees_the_ledger_amount()
    {
        await using var w=await C3TripWorld.CreateAsync("meter");
        await w.StartAsync();
        var startedAt=(await w.Lifecycle()).StartedAt!.Value;
        await w.DriveAsync();
        var key=Guid.NewGuid().ToString("N");
        var body=await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4,key:key);

        var meters=C3TripWorld.ExpectedMillimeters()/1000;
        var seconds=(int)(w.Clock.Now-startedAt).TotalSeconds;
        Assert.Equal(80,seconds);
        Assert.InRange(meters,1090,1110);
        var (fare,commission)=C3TripWorld.ExpectedFare(meters,seconds);
        Assert.Equal(C3TripWorld.BaseFare+meters+800,fare);
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,5L,meters,seconds,fare,commission),
            (t.Status,t.Version,t.ActualDistanceMeters!.Value,t.ActualDurationSeconds!.Value,t.FinalFareMinor!.Value,t.FinalCommissionMinor!.Value));
        Assert.NotEqual(t.FinalFareMinor,(await w.Read(db=>db.Set<FareQuote>().AsNoTracking().SingleAsync())).AmountMinorUnits);
        var meter=(await w.Meter())!;
        Assert.False(meter.Invalidated);Assert.NotNull(meter.SealedAt);Assert.Equal(5,meter.Samples);
        Assert.Equal(meter.EvidenceId,t.CompletionEvidenceId);

        // The completing response, the rider's trip, the captain's summary, the receipt and the earnings all show the ledger amount.
        var completed=JsonDocument.Parse(body).RootElement;
        Assert.Equal(fare,completed.GetProperty("finalFare").GetProperty("minorUnits").GetInt64());
        Assert.Equal(meters,completed.GetProperty("actualDistanceMeters").GetInt64());
        var riderView=JsonDocument.Parse(await w.Expect(200,"rider","GET",w.T)).RootElement;
        Assert.Equal(fare,riderView.GetProperty("finalFare").GetProperty("minorUnits").GetInt64());
        Assert.Equal(seconds,riderView.GetProperty("actualDurationSeconds").GetInt32());
        var summary=JsonDocument.Parse(await w.Expect(200,"captain","GET",w.T+"/financial-summary")).RootElement;
        Assert.Equal(fare,summary.GetProperty("fare").GetProperty("minorUnits").GetInt64());
        Assert.Equal(commission,summary.GetProperty("commission").GetProperty("minorUnits").GetInt64());
        // The receipt waits for the captain's cash confirmation.
        await w.Expect(409,"rider","GET",w.T+"/receipt",code:"state_conflict");
        var cashKey=Guid.NewGuid().ToString("N");
        var cash=JsonDocument.Parse(await w.Expect(200,"captain","POST",w.T+"/cash-confirmation",version:5,key:cashKey)).RootElement;
        Assert.Equal(fare,cash.GetProperty("amount").GetProperty("minorUnits").GetInt64());
        var receipt=JsonDocument.Parse(await w.Expect(200,"rider","GET",w.T+"/receipt")).RootElement;
        Assert.Equal(fare,receipt.GetProperty("paid").GetProperty("minorUnits").GetInt64());
        // The earnings window ends now, exclusive: a confirmation counts from the next instant.
        w.Clock.Now=w.Clock.Now.AddSeconds(1);
        var earnings=JsonDocument.Parse(await w.Expect(200,"captain","GET","/api/v1/earnings")).RootElement;
        Assert.Equal((1,fare,commission,fare-commission),(earnings.GetProperty("trips").GetInt32(),
            earnings.GetProperty("gross").GetProperty("minorUnits").GetInt64(),
            earnings.GetProperty("commission").GetProperty("minorUnits").GetInt64(),
            earnings.GetProperty("net").GetProperty("minorUnits").GetInt64()));
    }

    /// <summary>Rewritten to the owner-approved rule (round five): a gap over MeterMaximumGapSeconds (30 s) at a
    /// plausible speed no longer invalidates the meter. The 31 s leg (about 275 m, 9 m/s) is billed as the straight
    /// line, counted as one bridged gap, and the trip completes metered at the destination.</summary>
    [PostgresFact]
    public async Task A_gap_over_the_meter_maximum_at_a_plausible_speed_is_bridged_and_completion_is_metered()
    {
        await using var w=await C3TripWorld.CreateAsync("gap");
        await w.StartAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.25));
        w.Clock.Now=w.Clock.Now.AddSeconds(31);await w.FixOk(C3TripWorld.Between(0.5));
        var meter=(await w.Meter())!;
        Assert.False(meter.Invalidated);Assert.Equal((1,3),(meter.BridgedGaps,meter.Samples));
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.75));
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Destination);
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        var meters=C3TripWorld.ExpectedMillimeters()/1000;
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,5L,meters,91,C3TripWorld.ExpectedFare(meters,91).Fare,(TripFareBasis?)TripFareBasis.Metered),
            (t.Status,t.Version,t.ActualDistanceMeters!.Value,t.ActualDurationSeconds!.Value,t.FinalFareMinor!.Value,t.FareBasis));
        meter=(await w.Meter())!;
        Assert.False(meter.Invalidated);Assert.NotNull(meter.SealedAt);Assert.Equal(1,meter.BridgedGaps);
    }

    /// <summary>Rewritten to the owner-approved rule (round five): an impossible jump still invalidates the meter,
    /// but at the destination with a fresh fix the trip completes at exactly the booked quote, not trapped.</summary>
    [PostgresFact]
    public async Task A_physically_impossible_jump_invalidates_the_meter_and_completion_falls_back_to_the_booked_estimate()
    {
        await using var w=await C3TripWorld.CreateAsync("jump");
        await w.StartAsync();
        // 2.2 km in 10 s is 220 m/s, over the 50 m/s limit.
        w.Clock.Now=w.Clock.Now.AddSeconds(10);
        await w.FixOk(new(C3TripWorld.Pickup.Latitude+0.02,C3TripWorld.Pickup.Longitude));
        Assert.True((await w.Meter())!.Invalidated);
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Destination);
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,5L,t.QuotedFareMinor,(TripFareBasis?)TripFareBasis.Estimated),(t.Status,t.Version,t.FinalFareMinor!.Value,t.FareBasis));
        Assert.True((await w.Meter())!.Invalidated);
    }

    [PostgresFact]
    public async Task Completion_away_from_the_destination_or_on_a_stale_last_fix_is_refused_and_leaves_the_meter_open()
    {
        await using var w=await C3TripWorld.CreateAsync("endpoint");
        await w.StartAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.25));
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.5));
        // About 550 m short of the destination (endpoint radius 100 m).
        await w.Expect(409,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4,"state_conflict");
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.75));
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Destination);
        // At the destination but the last fix is 31 s old.
        w.Clock.Now=w.Clock.Now.AddSeconds(31);
        await w.Expect(409,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4,"state_conflict");
        var meter=(await w.Meter())!;
        Assert.False(meter.Invalidated);Assert.Null(meter.SealedAt);
        Assert.Equal((TripLifecycleStatus.InProgress,4L),((await w.Lifecycle()).Status,(await w.Lifecycle()).Version));
    }
}
