using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Identity;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Round five, the meter no longer traps a trip (owner-approved): a GPS gap at a plausible speed
/// is bridged with the straight line; an invalidated meter lets the captain complete at the destination at
/// exactly the booked estimate; control staff of the trip's city may complete a stuck trip at the estimate.
/// Reuses the round three world (gap 30 s, accuracy 10 m, speed 50 m/s, endpoint 100 m, staff completion
/// after the default 300 s). Fixture people are invented.</summary>
public sealed class C5TripMeterFallbackTests
{
    private const string StaffComplete="{\"action\":\"complete\",\"reasonCode\":\"meter_unavailable\"}";

    /// <summary>Adds control staff to the world: "staff" in the trip's city with every control permission,
    /// "foreign" with every permission in another city, "reader" in the trip's city without trp-01.transitionTrip.</summary>
    private static async Task AddStaffAsync(C3TripWorld w)
    {
        var all=OperationAuthorization.AllControlPermissions();
        var now=w.Clock.Now.AddMinutes(-1);
        UserAccount Control(string name,IReadOnlyList<string> permissions)
        {
            var a=new UserAccount(Guid.NewGuid(),"admin:c5"+name[..2]+Guid.NewGuid().ToString("N")[..6],"control",now);
            a.UpdateProfile("Staff "+name,name+"@example.test",null);a.SetPermissions([..permissions]);
            return a;
        }
        var owner=Control("owner",all);
        var members=new Dictionary<string,(UserAccount Account,Guid City)>
        {
            ["staff"]=(Control("staff",all),global::RouteRegistrationTests.TestCity),
            ["foreign"]=(Control("foreign",all),Guid.NewGuid()),
            ["reader"]=(Control("reader",[..all.Where(p=>p!="trp-01.transitionTrip")]),global::RouteRegistrationTests.TestCity),
        };
        await using(var db=w.Db())
        {
            db.Add(owner);db.AddRange(members.Values.Select(m=>m.Account));
            await StaffProvisioning.EnsureAsync(db,owner,"owner@example.test",all,now,default);
            await db.SaveChangesAsync();
            var role=(await db.Set<StaffRoleRecord>().SingleAsync(r=>r.Position==0)).Id;
            foreach(var (name,(account,city)) in members)
                db.Add(new StaffAssignment(account.Id,role,city,name+"@example.test",owner.Id,now));
            await db.SaveChangesAsync();
        }
        await using var scope=w.Factory.Services.CreateAsyncScope();
        var context=scope.ServiceProvider.GetRequiredService<Nuqla.Infrastructure.Persistence.NuqlaDbContext>();
        var sessions=scope.ServiceProvider.GetRequiredService<SessionService>();
        foreach(var (name,(account,_)) in members)
        {
            var client=w.Factory.CreateClient();
            client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",
                sessions.Create(await context.Set<UserAccount>().SingleAsync(x=>x.Id==account.Id)).AccessToken);
            w.Clients[name]=client;w.People[name]=account;
        }
        await context.SaveChangesAsync();
    }

    private static async Task<FareQuote> Quote(C3TripWorld w)=>await w.Read(db=>db.Set<FareQuote>().AsNoTracking().SingleAsync());

    private static async Task<JsonElement[]> Events(C3TripWorld w)=>
        JsonDocument.Parse(await w.Expect(200,"staff","GET",w.T+"/events?limit=100")).RootElement.GetProperty("items").EnumerateArray().ToArray();

    private static async Task<FleetDutyRecord> Duty(C3TripWorld w)=>
        await w.Read(db=>db.Set<FleetDutyRecord>().AsNoTracking().SingleAsync(d=>d.CaptainId==w.People["captain"].Id));

    /// <summary>A 45 s gap between two fixes 550 m apart (about 12 m/s, under the 50 m/s limit) used to
    /// invalidate the meter for good. Now the straight line is billed, the gap is counted on the meter and
    /// the timeline shows it; the trip completes metered.</summary>
    [PostgresFact]
    public async Task A_gap_at_a_plausible_speed_is_bridged_and_the_trip_completes_metered_with_the_straight_line()
    {
        await using var w=await C3TripWorld.CreateAsync("c5gap");
        await AddStaffAsync(w);
        await w.StartAsync();
        var started=(await w.Lifecycle()).StartedAt!.Value;
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.25));
        w.Clock.Now=w.Clock.Now.AddSeconds(45);await w.FixOk(C3TripWorld.Between(0.75));
        var bridgedAt=w.Clock.Now;
        var meter=(await w.Meter())!;
        Assert.False(meter.Invalidated);
        Assert.Equal((1,(DateTimeOffset?)bridgedAt,3),(meter.BridgedGaps,meter.LastGapBridgedAt,meter.Samples));
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Destination);
        var body=JsonDocument.Parse(await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4)).RootElement;

        long mm=0;var points=new[]{0.0,0.25,0.75,1.0}.Select(C3TripWorld.Between).ToArray();
        for(var i=1;i<points.Length;i++)mm+=(long)Math.Floor(Math.Max(0,points[i-1].DistanceMetersTo(points[i])-4)*1000);
        var meters=mm/1000;
        var (fare,commission)=C3TripWorld.ExpectedFare(meters,85);
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,meters,85,fare,commission,(TripFareBasis?)TripFareBasis.Metered),
            (t.Status,t.ActualDistanceMeters!.Value,t.ActualDurationSeconds!.Value,t.FinalFareMinor!.Value,t.FinalCommissionMinor!.Value,t.FareBasis));
        Assert.Equal(85,(int)(w.Clock.Now-started).TotalSeconds);
        Assert.InRange(meters,1090,1110);
        meter=(await w.Meter())!;
        Assert.Equal((1,false),(meter.BridgedGaps,meter.Invalidated));Assert.NotNull(meter.SealedAt);
        Assert.Equal("metered",body.GetProperty("fareBasis").GetString());
        Assert.Equal(fare,body.GetProperty("finalFare").GetProperty("minorUnits").GetInt64());
        Assert.Contains(body.GetProperty("timeline").EnumerateArray(),e=>e.TryGetProperty("eventKind",out var k)&&k.GetString()=="meter_gap_bridged");
        // Control 69: the history shows the bridged gap, at the fix that closed it, before the completion.
        var events=await Events(w);
        var gap=Array.FindIndex(events,e=>e.TryGetProperty("eventKind",out var k)&&k.GetString()=="meter_gap_bridged");
        Assert.True(gap>0);
        Assert.Equal(bridgedAt,events[gap].GetProperty("occurredAt").GetDateTimeOffset());
        Assert.Equal("completed",events[^1].GetProperty("status").GetString());
        Assert.False(events[^1].TryGetProperty("eventKind",out _));
    }

    /// <summary>An implausible jump still invalidates the meter, but no longer traps the trip: away from the
    /// destination completion is refused as before; at the destination with a fresh fix it completes at exactly
    /// the booked quote and commission, and the cash confirmation, receipt and earnings use that fare.</summary>
    [PostgresFact]
    public async Task After_a_jump_the_captain_completes_at_the_destination_at_exactly_the_booked_estimate()
    {
        await using var w=await C3TripWorld.CreateAsync("c5jump");
        await AddStaffAsync(w);
        await w.StartAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.25));
        var measured=(await w.Meter())!.DistanceMillimeters/1000;
        // 2.2 km in 10 s is 220 m/s, over the 50 m/s limit.
        w.Clock.Now=w.Clock.Now.AddSeconds(10);
        await w.FixOk(new(C3TripWorld.Pickup.Latitude+0.02,C3TripWorld.Pickup.Longitude));
        Assert.True((await w.Meter())!.Invalidated);
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.5));
        await w.Expect(409,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4,"state_conflict");
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Destination);
        // At the destination but the fix is 31 s old: still refused.
        w.Clock.Now=w.Clock.Now.AddSeconds(31);
        await w.Expect(409,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4,"state_conflict");
        await w.FixOk(C3TripWorld.Destination);
        var started=(await w.Lifecycle()).StartedAt!.Value;
        var body=JsonDocument.Parse(await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4)).RootElement;

        var quote=await Quote(w);
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,5L,(TripFareBasis?)TripFareBasis.Estimated),(t.Status,t.Version,t.FareBasis));
        Assert.Equal((quote.AmountMinorUnits,quote.CommissionMinorUnits),(t.FinalFareMinor!.Value,t.FinalCommissionMinor!.Value));
        Assert.Equal((t.QuotedFareMinor,t.QuotedCommissionMinor),(t.FinalFareMinor!.Value,t.FinalCommissionMinor!.Value));
        Assert.Equal((measured,(int)(w.Clock.Now-started).TotalSeconds),(t.ActualDistanceMeters!.Value,t.ActualDurationSeconds!.Value));
        Assert.Null(t.CompletionEvidenceId);
        var meter=(await w.Meter())!;
        Assert.True(meter.Invalidated);Assert.Null(meter.SealedAt);
        Assert.Equal("estimated",body.GetProperty("fareBasis").GetString());
        Assert.Equal(quote.AmountMinorUnits,body.GetProperty("finalFare").GetProperty("minorUnits").GetInt64());
        var events=await Events(w);
        Assert.Equal(("completed","estimated_fare"),(events[^1].GetProperty("status").GetString(),events[^1].GetProperty("eventKind").GetString()));
        Assert.Equal("estimated",JsonDocument.Parse(await w.Expect(200,"rider","GET",w.T)).RootElement.GetProperty("fareBasis").GetString());
        // The captain's duty is free again.
        Assert.NotEqual(w.Trip,(await Duty(w)).AssignedTrip);
        // Cash, receipt, summary and earnings all use the booked estimate.
        var summary=JsonDocument.Parse(await w.Expect(200,"captain","GET",w.T+"/financial-summary")).RootElement;
        Assert.Equal((quote.AmountMinorUnits,quote.CommissionMinorUnits),(summary.GetProperty("fare").GetProperty("minorUnits").GetInt64(),
            summary.GetProperty("commission").GetProperty("minorUnits").GetInt64()));
        var cash=JsonDocument.Parse(await w.Expect(200,"captain","POST",w.T+"/cash-confirmation",version:5)).RootElement;
        Assert.Equal(quote.AmountMinorUnits,cash.GetProperty("amount").GetProperty("minorUnits").GetInt64());
        Assert.Equal(quote.AmountMinorUnits,JsonDocument.Parse(await w.Expect(200,"rider","GET",w.T+"/receipt")).RootElement.GetProperty("paid").GetProperty("minorUnits").GetInt64());
        w.Clock.Now=w.Clock.Now.AddSeconds(1);
        var earnings=JsonDocument.Parse(await w.Expect(200,"captain","GET","/api/v1/earnings")).RootElement;
        Assert.Equal((1,quote.AmountMinorUnits,quote.CommissionMinorUnits,quote.AmountMinorUnits-quote.CommissionMinorUnits),
            (earnings.GetProperty("trips").GetInt32(),earnings.GetProperty("gross").GetProperty("minorUnits").GetInt64(),
            earnings.GetProperty("commission").GetProperty("minorUnits").GetInt64(),earnings.GetProperty("net").GetProperty("minorUnits").GetInt64()));
    }

    /// <summary>Staff way out: refused while the meter holds and the captain's fix is fresh; refused for staff of
    /// another city and staff without trp-01.transitionTrip; once the captain has been silent longer than the
    /// policy (300 s) it succeeds once at the booked estimate, replays with the same key, refuses a stale version,
    /// releases the captain's duty, writes an audit entry and leaves cash collection to the captain.</summary>
    [PostgresFact]
    public async Task Staff_complete_a_trip_whose_captain_went_silent_at_the_estimate_once_and_only_when_stuck()
    {
        await using var w=await C3TripWorld.CreateAsync("c5staff");
        await AddStaffAsync(w);
        await w.StartAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.25));
        // Valid meter, fresh fix: not stuck.
        await w.Expect(409,"staff","POST",w.T+"/actions",StaffComplete,4,"state_conflict");
        // Exactly 300 s of silence is not yet over the policy.
        w.Clock.Now=w.Clock.Now.AddSeconds(300);
        await w.Expect(409,"staff","POST",w.T+"/actions",StaffComplete,4,"state_conflict");
        w.Clock.Now=w.Clock.Now.AddSeconds(1);
        // Another city, or no permission: refused even though the trip is stuck.
        await w.Expect(403,"foreign","POST",w.T+"/actions",StaffComplete,4);
        await w.Expect(403,"reader","POST",w.T+"/actions",StaffComplete,4);
        // The captain may not use the staff reason; staff must give it.
        await w.Expect(400,"captain","POST",w.T+"/actions",StaffComplete,4);
        await w.Expect(400,"staff","POST",w.T+"/actions",C3TripWorld.Complete,4);
        Assert.Equal((TripLifecycleStatus.InProgress,4L),((await w.Lifecycle()).Status,(await w.Lifecycle()).Version));
        Assert.Equal(w.Trip,(await Duty(w)).AssignedTrip);

        var key=Guid.NewGuid().ToString("N");
        var first=await w.Expect(200,"staff","POST",w.T+"/actions",StaffComplete,4,key:key);
        var replay=await w.Expect(200,"staff","POST",w.T+"/actions",StaffComplete,4,key:key);
        Assert.Equal(first,replay);
        await w.Expect(412,"staff","POST",w.T+"/actions",StaffComplete,4,"version_conflict");
        var body=JsonDocument.Parse(first).RootElement;
        Assert.Equal(("completed",5L,"estimated"),(body.GetProperty("status").GetString(),body.GetProperty("version").GetInt64(),body.GetProperty("fareBasis").GetString()));
        var quote=await Quote(w);
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,5L,(TripFareBasis?)TripFareBasis.Estimated,quote.AmountMinorUnits,quote.CommissionMinorUnits),
            (t.Status,t.Version,t.FareBasis,t.FinalFareMinor!.Value,t.FinalCommissionMinor!.Value));
        Assert.Null(t.CashConfirmedAt);
        var meter=(await w.Meter())!;
        Assert.True(meter.Invalidated);Assert.Null(meter.SealedAt);
        Assert.NotEqual(w.Trip,(await Duty(w)).AssignedTrip);
        var audit=await w.Read(db=>db.Set<AuditEntry>().AsNoTracking().Where(a=>a.ResourceId==w.Trip).ToListAsync());
        var entry=Assert.Single(audit);
        Assert.Equal((w.People["staff"].Id,"trip.complete_at_estimate","trip"),(entry.ActorId,entry.Action,entry.ResourceType));
        Assert.Equal("meter_unavailable:"+quote.AmountMinorUnits,entry.After);
        var events=await Events(w);
        Assert.Equal("estimated_fare",events[^1].GetProperty("eventKind").GetString());
        // Cash collection stays with the captain, at the estimate.
        var cash=JsonDocument.Parse(await w.Expect(200,"captain","POST",w.T+"/cash-confirmation",version:5)).RootElement;
        Assert.Equal(quote.AmountMinorUnits,cash.GetProperty("amount").GetProperty("minorUnits").GetInt64());
    }

    /// <summary>With an invalidated meter the trip is stuck even while the captain's fix is fresh.</summary>
    [PostgresFact]
    public async Task Staff_complete_a_trip_whose_meter_was_invalidated_while_the_captain_is_still_reporting()
    {
        await using var w=await C3TripWorld.CreateAsync("c5invalid");
        await AddStaffAsync(w);
        await w.StartAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(20);await w.FixOk(C3TripWorld.Between(0.25),10.5);
        Assert.True((await w.Meter())!.Invalidated);
        w.Clock.Now=w.Clock.Now.AddSeconds(5);await w.FixOk(C3TripWorld.Between(0.3));
        var body=JsonDocument.Parse(await w.Expect(200,"staff","POST",w.T+"/actions",StaffComplete,4)).RootElement;
        Assert.Equal("estimated",body.GetProperty("fareBasis").GetString());
        var quote=await Quote(w);
        Assert.Equal(quote.AmountMinorUnits,(await w.Lifecycle()).FinalFareMinor);
        Assert.NotEqual(w.Trip,(await Duty(w)).AssignedTrip);
        Assert.Single(await w.Read(db=>db.Set<AuditEntry>().AsNoTracking().Where(a=>a.ResourceId==w.Trip&&a.Action=="trip.complete_at_estimate").ToListAsync()));
        // Nothing left to complete.
        await w.Expect(409,"staff","POST",w.T+"/actions",StaffComplete,5,"invalid_trip_transition");
    }
}
