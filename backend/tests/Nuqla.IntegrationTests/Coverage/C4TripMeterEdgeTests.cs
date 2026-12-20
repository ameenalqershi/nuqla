using System.Globalization;
using System.Net.Http.Headers;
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
using Nuqla.Application.Identity;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Round four: builds the same world as C3TripWorld (same people, trip, route and tariff rates)
/// but lets a test change the CashCycle settings (meter duration, sample cap, peak) and the tariff's peak
/// multiplier, then hands back a C3TripWorld so every helper of round three is reused. Fixture people are
/// invented.</summary>
internal static class C4TripWorld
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

    public static async Task<C3TripWorld> CreateAsync(string name,Action<Dictionary<string,string?>>? configure=null,
        int peakMultiplierBasisPoints=10_000,bool bookedAtPeak=false)
    {
        var pg=new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test",pg.Database??"",StringComparison.Ordinal);
        pg.Database="nuqla_c4_"+name+"_"+Guid.NewGuid().ToString("N")[..12]+"_test";
        var builder=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(builder,pg.ConnectionString);
        var clock=new TestClock{Now=new DateTimeOffset(DateTimeOffset.UtcNow.UtcTicks/TimeSpan.TicksPerSecond*TimeSpan.TicksPerSecond,TimeSpan.Zero)};
        var start=clock.Now.AddMinutes(-30);
        var settings=global::RouteRegistrationTests.QualificationSettings();
        settings["CashCycle:EnableReportedNoShow"]="true";settings["CashCycle:NoShowPolicyId"]=Guid.NewGuid().ToString();
        settings["CashCycle:NoShowPolicyVersion"]="1";settings["CashCycle:NoShowMinimumWaitSeconds"]=C3TripWorld.NoShowWaitSeconds.ToString(CultureInfo.InvariantCulture);
        global::RouteRegistrationTests.EnableDocuments(settings);global::RouteRegistrationTests.EnableJoining(settings);
        settings["ConnectionStrings:Nuqla"]=pg.ConnectionString;
        configure?.Invoke(settings);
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
            await using(var unit=await new EfUnitOfWork(setup).BeginAsync("c4-world",default))
            {
                new ZoneRepository(setup).Add(new(zone,city,"Zone A",[new(15.2,44.1),new(15.2,44.4),new(15.5,44.4),new(15.5,44.1)],true,10_000,1));
                await unit.CommitAsync(default);
            }
            var category=new FleetCategory(Guid.NewGuid(),"Economy",4,true,null);
            var vehicle=new RegisteredVehicle(Guid.NewGuid(),people["captain"].Id,category,"Make","Model","T-0004","White",4,2020);
            vehicle.Review(1,true,category,true);
            tariff=new FareTariff(Guid.NewGuid(),zone,category.Id,1,C3TripWorld.BaseFare,C3TripWorld.PerKilometer,C3TripWorld.PerMinute,
                0,0,peakMultiplierBasisPoints,C3TripWorld.CommissionBasisPoints,start,true);
            setup.AddRange(category,vehicle,tariff);
            var at=start.AddMinutes(1);
            var quote=FareCalculator.Issue(people["rider"].Id,Guid.NewGuid(),Guid.NewGuid(),zone,category.Id,4,1100,120,bookedAtPeak,tariff,at,TimeSpan.FromMinutes(5));
            quote.BindRouteEvidence(new(zone,1,10_000,zone,1,10_000,1,C3TripWorld.Pickup.Latitude,C3TripWorld.Pickup.Longitude,
                C3TripWorld.Destination.Latitude,C3TripWorld.Destination.Longitude,at));
            setup.Add(new FareQuotePresentation(quote,new(new(quote.PickupId,"Pickup","Pickup",C3TripWorld.Pickup.Latitude,C3TripWorld.Pickup.Longitude),
                new(quote.DestinationId,"Destination","Destination",C3TripWorld.Destination.Latitude,C3TripWorld.Destination.Longitude),"Economy",35,60)));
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

    /// <summary>FareCalculator with a peak multiplier: one rounding of base+distance+time times the
    /// multiplier, half up; commission half up.</summary>
    public static (long Fare,long Commission) ExpectedFare(long baseFare,long perKm,long perMin,int commissionBp,int multiplierBp,long meters,int seconds)
    {
        var unrounded=((System.Numerics.BigInteger)baseFare*60_000+(System.Numerics.BigInteger)perKm*meters*60+(System.Numerics.BigInteger)perMin*seconds*1000)*multiplierBp;
        var den=(System.Numerics.BigInteger)60_000*10_000;
        var whole=System.Numerics.BigInteger.DivRem(unrounded,den,out var rem);
        var fare=(long)(rem*2>=den?whole+1:whole);
        var c=fare*commissionBp;
        return (fare,c/10_000+((c%10_000)*2>=10_000?1:0));
    }

    /// <summary>Drives from the pickup to the destination in the given number of equal legs, one fix (accuracy 2 m) per leg.</summary>
    public static async Task DriveAsync(C3TripWorld w,int legs,int secondsPerLeg)
    {
        for(var i=1;i<=legs;i++)
        {
            w.Clock.Now=w.Clock.Now.AddSeconds(secondsPerLeg);
            await w.FixOk(C3TripWorld.Between((double)i/legs));
        }
    }

    public static long ExpectedMillimeters(int legs,double accuracy=2)
    {
        long mm=0;var points=Enumerable.Range(0,legs+1).Select(i=>C3TripWorld.Between((double)i/legs)).ToArray();
        for(var i=1;i<points.Length;i++)mm+=(long)Math.Floor(Math.Max(0,points[i-1].DistanceMetersTo(points[i])-2*accuracy)*1000);
        return mm;
    }
}

/// <summary>Round four, the meter's edges: the configured maximum duration and sample cap (TripMeter.Observe
/// and TripMeteringAuthority never meter past them; since round five the trip falls back to the booked estimate), the per-fix accuracy limit during the ride, the booked tariff
/// revision against a later revision, and the peak multiplier at completion. Every effect is read back from the
/// database and the API.</summary>
public sealed class C4TripMeterEdgeTests
{
    /// <summary>Since round five an invalidated meter no longer traps the trip: completion at the destination
    /// bills exactly the booked quote and commission, with no sealed evidence and no payment operation.</summary>
    private static async Task AssertCompletedAtEstimate(C3TripWorld w)
    {
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,5L,(TripFareBasis?)TripFareBasis.Estimated),(t.Status,t.Version,t.FareBasis));
        Assert.Equal((t.QuotedFareMinor,t.QuotedCommissionMinor),(t.FinalFareMinor!.Value,t.FinalCommissionMinor!.Value));
        Assert.Null(t.CompletionEvidenceId);
        var meter=(await w.Meter())!;
        Assert.True(meter.Invalidated);Assert.Null(meter.SealedAt);
        Assert.Equal(0,await w.Read(db=>db.Set<PaymentOperation>().CountAsync(p=>p.TripId==w.Trip)));
        var summary=JsonDocument.Parse(await w.Expect(200,"captain","GET",w.T+"/financial-summary")).RootElement;
        Assert.Equal(t.QuotedFareMinor,summary.GetProperty("fare").GetProperty("minorUnits").GetInt64());
    }

    /// <summary>MeterMaximumDurationSeconds is the shortest allowed by MeteredTripPolicy.Validate (60 s).
    /// A trip measured to exactly 60 s completes and bills 60 s.</summary>
    [PostgresFact]
    public async Task A_trip_completed_at_exactly_the_meter_maximum_duration_is_priced_for_that_duration()
    {
        await using var w=await C4TripWorld.CreateAsync("dur60",s=>s["CashCycle:MeterMaximumDurationSeconds"]="60");
        await w.StartAsync();
        var started=(await w.Lifecycle()).StartedAt!.Value;
        await C4TripWorld.DriveAsync(w,4,15);
        Assert.Equal(started.AddSeconds(60),w.Clock.Now);
        var body=await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        var meters=C4TripWorld.ExpectedMillimeters(4)/1000;
        var (fare,commission)=C3TripWorld.ExpectedFare(meters,60);
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,5L,meters,60,fare,commission),
            (t.Status,t.Version,t.ActualDistanceMeters!.Value,t.ActualDurationSeconds!.Value,t.FinalFareMinor!.Value,t.FinalCommissionMinor!.Value));
        Assert.Equal(fare,JsonDocument.Parse(body).RootElement.GetProperty("finalFare").GetProperty("minorUnits").GetInt64());
        Assert.NotNull((await w.Meter())!.SealedAt);
    }

    /// <summary>Rewritten to the owner-approved rule (round five). The meter never seals a trip measured past the
    /// maximum duration, and a fix recorded past it invalidates the meter; the trip is no longer trapped: completion
    /// at the destination with a fresh fix falls back to the booked estimate.</summary>
    [PostgresFact]
    public async Task A_trip_over_the_meter_maximum_duration_is_not_metered_and_completes_at_the_booked_estimate()
    {
        await using var w=await C4TripWorld.CreateAsync("dur61",s=>s["CashCycle:MeterMaximumDurationSeconds"]="60");
        await w.StartAsync();
        await C4TripWorld.DriveAsync(w,4,15);
        var meter=(await w.Meter())!;
        Assert.False(meter.Invalidated);Assert.Null(meter.SealedAt);Assert.Equal(5,meter.Samples);
        // A new fix recorded past the maximum invalidates the meter; it is never sealed.
        w.Clock.Now=w.Clock.Now.AddSeconds(1);
        await w.FixOk(C3TripWorld.Destination);
        meter=(await w.Meter())!;
        Assert.True(meter.Invalidated);Assert.Equal(5,meter.Samples);
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        await AssertCompletedAtEstimate(w);
        Assert.Equal(61,(await w.Lifecycle()).ActualDurationSeconds);
    }

    /// <summary>Completion asked past the maximum duration with a still-valid meter and a fresh destination fix
    /// (recorded at +60 s, asked at +61 s): not sealed, completes at the booked estimate.</summary>
    [PostgresFact]
    public async Task Completion_asked_after_the_meter_maximum_duration_falls_back_to_the_booked_estimate()
    {
        await using var w=await C4TripWorld.CreateAsync("dur61b",s=>s["CashCycle:MeterMaximumDurationSeconds"]="60");
        await w.StartAsync();
        await C4TripWorld.DriveAsync(w,4,15);
        w.Clock.Now=w.Clock.Now.AddSeconds(1);
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        await AssertCompletedAtEstimate(w);
        Assert.Equal(C4TripWorld.ExpectedMillimeters(4)/1000,(await w.Lifecycle()).ActualDistanceMeters);
    }

    /// <summary>TripMeter.Observe: Samples (the start anchor counts as one) may reach MeterMaximumSamples; a fix
    /// arriving when the cap is already reached invalidates the meter. Cap 5 is exactly the anchor plus four legs.</summary>
    [PostgresFact]
    public async Task A_meter_reaching_exactly_its_sample_cap_completes_with_the_full_distance()
    {
        await using var w=await C4TripWorld.CreateAsync("cap5",s=>s["CashCycle:MeterMaximumSamples"]="5");
        await w.StartAsync();
        await w.DriveAsync();
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        var meter=(await w.Meter())!;
        Assert.Equal(5,meter.Samples);Assert.False(meter.Invalidated);Assert.NotNull(meter.SealedAt);
        var meters=C3TripWorld.ExpectedMillimeters()/1000;
        var t=await w.Lifecycle();
        Assert.Equal((meters,C3TripWorld.ExpectedFare(meters,80).Fare),(t.ActualDistanceMeters!.Value,t.FinalFareMinor!.Value));
    }

    /// <summary>Rewritten to the owner-approved rule (round five): the meter is still invalidated, completion
    /// at the destination falls back to the booked estimate instead of being refused.</summary>
    [PostgresFact]
    public async Task A_fix_beyond_the_meter_sample_cap_invalidates_the_meter_and_completion_falls_back_to_the_estimate()
    {
        await using var w=await C4TripWorld.CreateAsync("cap4",s=>s["CashCycle:MeterMaximumSamples"]="4");
        await w.StartAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.25));
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.5));
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.75));
        var meter=(await w.Meter())!;
        Assert.Equal(4,meter.Samples);Assert.False(meter.Invalidated);
        // The fifth sample is over the cap: the location itself is accepted, the meter is not.
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Destination);
        meter=(await w.Meter())!;
        Assert.True(meter.Invalidated);Assert.Equal(4,meter.Samples);
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        await AssertCompletedAtEstimate(w);
    }

    /// <summary>A fix whose accuracy is worse than MeterMaximumAccuracyMeters (10 m) but within the location
    /// limit (50 m) is accepted as a location yet permanently invalidates the meter. 10 m exactly is allowed.
    /// Rewritten to the owner-approved rule (round five): completion then falls back to the booked estimate.</summary>
    [PostgresFact]
    public async Task A_fix_with_accuracy_worse_than_the_meter_limit_during_the_ride_invalidates_the_meter_for_good()
    {
        await using var w=await C3TripWorld.CreateAsync("accuracy");
        await w.StartAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.25),10);
        var meter=(await w.Meter())!;
        Assert.False(meter.Invalidated);Assert.Equal(2,meter.Samples);
        var billed=meter.DistanceMillimeters;
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.5),10.5);
        meter=(await w.Meter())!;
        Assert.True(meter.Invalidated);Assert.Equal((2,billed),(meter.Samples,meter.DistanceMillimeters));
        // Precise fixes afterwards do not heal it.
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.75));
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Destination);
        Assert.Equal((true,2,billed),((await w.Meter())!.Invalidated,(await w.Meter())!.Samples,(await w.Meter())!.DistanceMillimeters));
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        await AssertCompletedAtEstimate(w);
        Assert.Equal(billed/1000,(await w.Lifecycle()).ActualDistanceMeters);
    }

    /// <summary>TripLifecycle.MarkCompleted prices with the trip's booked tariff revision (TariffId+TariffVersion);
    /// TripCompletionService loads exactly that revision. A revision approved after the booking (new rates) and a
    /// further one disabling the tariff do not change the fare.</summary>
    [PostgresFact]
    public async Task A_tariff_revised_after_booking_does_not_change_the_fare_the_booked_revision_prices_the_trip()
    {
        await using var w=await C3TripWorld.CreateAsync("revised");
        await w.ArriveAsync();
        // Two later revisions, as PricingService.Revise builds them: version 2 triples the rates, version 3 disables.
        var v1=w.Tariff;
        var v2=new FareTariff(v1.Id,v1.ZoneId,v1.CategoryId,2,15_000,3_000,1_800,20_000,0,10_000,2_500,w.Clock.Now,true);
        var v3=new FareTariff(v1.Id,v1.ZoneId,v1.CategoryId,3,15_000,3_000,1_800,20_000,0,10_000,2_500,w.Clock.Now,false);
        await using(var db=w.Db()){db.AddRange(v2,v3);await db.SaveChangesAsync();}
        w.Clock.Now=w.Clock.Now.AddSeconds(5);
        await w.FixOk(C3TripWorld.Pickup);
        var code=JsonDocument.Parse(await w.Expect(200,"rider","GET",w.T+"/start-code")).RootElement.GetProperty("code").GetString()!;
        await w.Expect(200,"captain","POST",w.T+"/actions","{\"action\":\"start\",\"startCode\":\""+code+"\"}",3);
        await w.DriveAsync();
        var body=await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);

        var meters=C3TripWorld.ExpectedMillimeters()/1000;
        var (fare,commission)=C3TripWorld.ExpectedFare(meters,80);
        var (revisedFare,_)=C4TripWorld.ExpectedFare(15_000,3_000,1_800,2_500,10_000,meters,80);
        Assert.NotEqual(fare,revisedFare);
        var t=await w.Lifecycle();
        Assert.Equal((1L,v1.Id),(t.TariffVersion,t.TariffId));
        Assert.Equal((TripLifecycleStatus.Completed,fare,commission),(t.Status,t.FinalFareMinor!.Value,t.FinalCommissionMinor!.Value));
        Assert.Equal(fare,JsonDocument.Parse(body).RootElement.GetProperty("finalFare").GetProperty("minorUnits").GetInt64());
        var summary=JsonDocument.Parse(await w.Expect(200,"captain","GET",w.T+"/financial-summary")).RootElement;
        Assert.Equal((fare,commission),(summary.GetProperty("fare").GetProperty("minorUnits").GetInt64(),
            summary.GetProperty("commission").GetProperty("minorUnits").GetInt64()));
        // The revisions are stored untouched alongside the booked one.
        Assert.Equal(3,await w.Read(db=>db.Set<FareTariff>().CountAsync(x=>x.Id==v1.Id)));
    }

    /// <summary>Peak is a host policy (CashCycle:PeakApplies) used both when booking and by the meter's seal:
    /// with peak on, the completed fare is the metered amount times the booked tariff's peak multiplier
    /// (one rounding), and FinalPeakApplies is recorded.</summary>
    [PostgresFact]
    public async Task With_peak_pricing_on_completion_applies_the_booked_tariff_peak_multiplier_to_the_metered_fare()
    {
        await using var w=await C4TripWorld.CreateAsync("peak",s=>s["CashCycle:PeakApplies"]="true",peakMultiplierBasisPoints:15_000,bookedAtPeak:true);
        await w.StartAsync();
        await w.DriveAsync();
        var body=await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        var meters=C3TripWorld.ExpectedMillimeters()/1000;
        var (fare,commission)=C4TripWorld.ExpectedFare(C3TripWorld.BaseFare,C3TripWorld.PerKilometer,C3TripWorld.PerMinute,
            C3TripWorld.CommissionBasisPoints,15_000,meters,80);
        var offPeak=C3TripWorld.ExpectedFare(meters,80).Fare;
        Assert.True(fare>offPeak,$"{fare} vs {offPeak}");
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,true,fare,commission),(t.Status,t.FinalPeakApplies!.Value,t.FinalFareMinor!.Value,t.FinalCommissionMinor!.Value));
        Assert.Equal(fare,JsonDocument.Parse(body).RootElement.GetProperty("finalFare").GetProperty("minorUnits").GetInt64());
        var cash=JsonDocument.Parse(await w.Expect(200,"captain","POST",w.T+"/cash-confirmation",version:5)).RootElement;
        Assert.Equal(fare,cash.GetProperty("amount").GetProperty("minorUnits").GetInt64());
        Assert.Equal(fare,JsonDocument.Parse(await w.Expect(200,"rider","GET",w.T+"/receipt")).RootElement.GetProperty("paid").GetProperty("minorUnits").GetInt64());
    }

    [PostgresFact]
    public async Task With_peak_pricing_off_completion_records_no_peak_and_ignores_the_tariff_multiplier()
    {
        await using var w=await C4TripWorld.CreateAsync("offpeak",peakMultiplierBasisPoints:15_000);
        await w.StartAsync();
        await w.DriveAsync();
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        var meters=C3TripWorld.ExpectedMillimeters()/1000;
        var t=await w.Lifecycle();
        Assert.Equal((false,C3TripWorld.ExpectedFare(meters,80).Fare),(t.FinalPeakApplies!.Value,t.FinalFareMinor!.Value));
    }
}
