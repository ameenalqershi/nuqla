using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Fleet;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Round four, the no-show's edges: TripNoShowService requires the wait to have elapsed on the server
/// clock, the arrival authority to accept the captain's current fix (near the pickup, fresh), and that fix to be
/// recorded after the wait ended. Anything less is refused and leaves the trip Arrived at version 3 with the
/// captain still holding it. A rider cancellation racing the no-show leaves exactly one outcome.</summary>
public sealed class C4NoShowEdgeTests
{
    private static async Task AssertStillArrived(C3TripWorld w)
    {
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Arrived,3L),(t.Status,t.Version));
        Assert.Null(t.NoShowObservedAt);Assert.Null(t.NoShowPolicyId);Assert.Null(t.CancelledAt);
        var duty=await w.Read(db=>db.Set<FleetDutyRecord>().AsNoTracking().SingleAsync(d=>d.CaptainId==w.People["captain"].Id));
        Assert.Equal(w.Trip,duty.AssignedTrip);
        Assert.Contains("\"status\":\"arrived\"",await w.Expect(200,"rider","GET",w.T));
    }

    [PostgresFact]
    public async Task A_no_show_before_the_wait_ends_is_refused_even_with_a_fresh_fix_at_the_pickup()
    {
        await using var w=await C3TripWorld.CreateAsync("nswait");
        await w.ArriveAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(C3TripWorld.NoShowWaitSeconds-1);
        await w.FixOk(C3TripWorld.Pickup);
        // The captain is told how long is left.
        var refused=await w.Expect(409,"captain","POST",w.T+"/actions",C3TripWorld.NoShow,3,"state_conflict");
        Assert.Contains("أقل من دقيقة",System.Text.Json.JsonDocument.Parse(refused).RootElement.GetProperty("title").GetString());
        await AssertStillArrived(w);
    }

    [PostgresFact]
    public async Task A_no_show_after_the_wait_on_a_stale_fix_is_refused_and_leaves_the_trip_arrived()
    {
        await using var w=await C3TripWorld.CreateAsync("nsstale");
        await w.ArriveAsync();
        // No fix since the arrival: the latest is 120 s old (location maximum age 30 s).
        w.Clock.Now=w.Clock.Now.AddSeconds(C3TripWorld.NoShowWaitSeconds);
        await w.Expect(409,"captain","POST",w.T+"/actions",C3TripWorld.NoShow,3,"state_conflict");
        // A fix at the pickup taken 31 s ago (after the wait began but now stale) is refused too.
        await w.FixOk(C3TripWorld.Pickup);
        w.Clock.Now=w.Clock.Now.AddSeconds(31);
        await w.Expect(409,"captain","POST",w.T+"/actions",C3TripWorld.NoShow,3,"state_conflict");
        await AssertStillArrived(w);
        // The rule is about evidence, not a lock-out: a fresh fix then succeeds once.
        await w.FixOk(C3TripWorld.Pickup);
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.NoShow,3);
        Assert.Equal((TripLifecycleStatus.NoShow,4L),((await w.Lifecycle()).Status,(await w.Lifecycle()).Version));
    }

    /// <summary>The fix must be recorded at or after ArrivedAt + wait (TripNoShowService and
    /// TripLifecycle.ReportNoShow): a fresh pickup fix recorded one second before the wait ended does not count.</summary>
    [PostgresFact]
    public async Task A_no_show_on_a_fix_recorded_before_the_wait_ended_is_refused_though_the_fix_is_fresh()
    {
        await using var w=await C3TripWorld.CreateAsync("nsearly");
        await w.ArriveAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(C3TripWorld.NoShowWaitSeconds-1);
        await w.FixOk(C3TripWorld.Pickup);
        w.Clock.Now=w.Clock.Now.AddSeconds(2);
        await w.Expect(409,"captain","POST",w.T+"/actions",C3TripWorld.NoShow,3,"state_conflict");
        await AssertStillArrived(w);
    }

    [PostgresFact]
    public async Task A_no_show_after_the_wait_away_from_the_pickup_is_refused_and_leaves_the_trip_arrived()
    {
        await using var w=await C3TripWorld.CreateAsync("nsaway");
        await w.ArriveAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(C3TripWorld.NoShowWaitSeconds);
        // About 550 m away (arrival radius 100 m).
        await w.FixOk(C3TripWorld.Between(0.5));
        var (away,awayBody)=await w.Send("captain","POST",w.T+"/actions",C3TripWorld.NoShow,3);
        Assert.True(away is 403 or 409,$"{away} {awayBody}");
        // Near enough by distance (about 90 m) but the accuracy (20 m) carries it past the 100 m radius.
        w.Clock.Now=w.Clock.Now.AddSeconds(5);
        await w.FixOk(new(C3TripWorld.Pickup.Latitude+0.00081,C3TripWorld.Pickup.Longitude),20);
        var (fuzzy,fuzzyBody)=await w.Send("captain","POST",w.T+"/actions",C3TripWorld.NoShow,3);
        Assert.True(fuzzy is 403 or 409,$"{fuzzy} {fuzzyBody}");
        await AssertStillArrived(w);
        Assert.Equal(0,await w.Read(db=>db.Set<PaymentOperation>().CountAsync(p=>p.TripId==w.Trip)));
    }

    [PostgresFact]
    public async Task A_no_show_and_a_rider_cancellation_racing_after_the_wait_leave_exactly_one_outcome()
    {
        await using var w=await C3TripWorld.CreateAsync("nsrace");
        await w.ArriveAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(C3TripWorld.NoShowWaitSeconds);
        await w.FixOk(C3TripWorld.Pickup);
        var quote=JsonDocument.Parse(await w.Expect(200,"rider","POST",w.T+"/cancellation-quote","{\"reasonCode\":\"changed\"}"))
            .RootElement.GetProperty("id").GetString()!;
        var cancel="{\"action\":\"cancel\",\"reasonCode\":\"changed\",\"cancellationQuoteId\":\""+quote+"\"}";
        var results=await Task.WhenAll(
            w.Send("captain","POST",w.T+"/actions",C3TripWorld.NoShow,3),
            w.Send("rider","POST",w.T+"/actions",cancel,3));
        Assert.All(results,r=>Assert.True(r.Status<500,$"{r.Status} {r.Body}"));
        Assert.Single(results,r=>r.Status==200);
        var t=await w.Lifecycle();
        Assert.Equal(4L,t.Version);
        if(results[0].Status==200)
        {
            Assert.Equal(TripLifecycleStatus.NoShow,t.Status);
            Assert.NotNull(t.NoShowObservedAt);Assert.Null(t.CancelledAt);Assert.Null(t.CancellationQuoteId);
            Assert.Contains("\"status\":\"noShow\"",results[0].Body);
        }
        else
        {
            Assert.Equal(TripLifecycleStatus.Cancelled,t.Status);
            Assert.NotNull(t.CancelledAt);Assert.Equal(Guid.Parse(quote),t.CancellationQuoteId);
            Assert.Null(t.NoShowObservedAt);Assert.Null(t.NoShowPolicyId);
        }
        Assert.Null(t.FinalFareMinor);Assert.Null(t.StartedAt);
        Assert.Equal(0,await w.Read(db=>db.Set<TripMeter>().CountAsync()));
        // Either way the captain is released once.
        var duty=await w.Read(db=>db.Set<FleetDutyRecord>().AsNoTracking().SingleAsync(d=>d.CaptainId==w.People["captain"].Id));
        Assert.NotEqual(w.Trip,duty.AssignedTrip);
        // Late retries of both actions, at the new version, are refused and change nothing.
        var (lateNoShow,_)=await w.Send("captain","POST",w.T+"/actions",C3TripWorld.NoShow,4);
        var (lateCancel,_)=await w.Send("rider","POST",w.T+"/actions",cancel,4);
        Assert.InRange(lateNoShow,400,499);Assert.InRange(lateCancel,400,499);
        var after=await w.Lifecycle();
        Assert.Equal((t.Status,4L,t.CancelledAt,t.NoShowObservedAt),(after.Status,after.Version,after.CancelledAt,after.NoShowObservedAt));
        Assert.Equal(0,await w.Read(db=>db.Set<PaymentOperation>().CountAsync(p=>p.TripId==w.Trip)));
    }
}
