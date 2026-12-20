using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Trips;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Round three, repeats and races at the end of a metered trip: a repeated or concurrent
/// completion, cash confirmation or rating applies once, and a cancellation racing the start or the
/// completion leaves exactly one outcome with consistent money rows.</summary>
public sealed class C3TripRaceTests
{
    private static long Minor(string json,string property)=>JsonDocument.Parse(json).RootElement.GetProperty(property).GetProperty("minorUnits").GetInt64();

    private static async Task<(long Trips,long Gross)> Earnings(C3TripWorld w)
    {
        var e=JsonDocument.Parse(await w.Expect(200,"captain","GET","/api/v1/earnings")).RootElement;
        return (e.GetProperty("trips").GetInt32(),e.GetProperty("gross").GetProperty("minorUnits").GetInt64());
    }

    [PostgresFact]
    public async Task Complete_and_cash_confirmation_sent_twice_with_one_key_apply_once()
    {
        await using var w=await C3TripWorld.CreateAsync("repeat");
        await w.StartAsync();await w.DriveAsync();
        var key=Guid.NewGuid().ToString("N");
        var first=await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4,key:key);
        var sealedAt=(await w.Meter())!.SealedAt;
        w.Clock.Now=w.Clock.Now.AddSeconds(5);
        Assert.Equal(first,await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4,key:key));
        // A new key for the same completion is a stale version, not a second completion.
        await w.Expect(412,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4,"version_conflict");
        await w.Expect(409,"captain","POST",w.T+"/actions",C3TripWorld.Complete,5,"invalid_trip_transition");
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,5L),(t.Status,t.Version));
        Assert.Equal(sealedAt,(await w.Meter())!.SealedAt);
        var fare=t.FinalFareMinor!.Value;

        var cashKey=Guid.NewGuid().ToString("N");
        var cash=await w.Expect(200,"captain","POST",w.T+"/cash-confirmation",version:5,key:cashKey);
        w.Clock.Now=w.Clock.Now.AddSeconds(5);
        Assert.Equal(cash,await w.Expect(200,"captain","POST",w.T+"/cash-confirmation",version:5,key:cashKey));
        Assert.Equal(fare,Minor(cash,"amount"));
        // Same key for another version is a conflict; a new key is refused: the cash is already recorded.
        await w.Expect(409,"captain","POST",w.T+"/cash-confirmation",version:6,code:"idempotency_conflict",key:cashKey);
        await w.Expect(412,"captain","POST",w.T+"/cash-confirmation",version:5,code:"version_conflict");
        await w.Expect(409,"captain","POST",w.T+"/cash-confirmation",version:6,code:"state_conflict");
        t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,6L,fare),(t.Status,t.Version,t.AmountDueMinor!.Value));
        Assert.Equal((1L,fare),await Earnings(w));
        Assert.Equal(fare,Minor(await w.Expect(200,"captain","GET",w.T+"/financial-summary"),"cashCollected"));
    }

    [PostgresFact]
    public async Task Two_concurrent_completes_with_different_keys_complete_the_trip_once()
    {
        await using var w=await C3TripWorld.CreateAsync("racecomplete");
        await w.StartAsync();await w.DriveAsync();
        var results=await Task.WhenAll(Enumerable.Range(0,4).Select(_=>w.Send("captain","POST",w.T+"/actions",C3TripWorld.Complete,4)));
        Assert.Single(results,r=>r.Status==200);
        Assert.All(results.Where(r=>r.Status!=200),r=>Assert.True(r.Status==412&&r.Body.Contains("version_conflict"),$"{r.Status} {r.Body}"));
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,5L),(t.Status,t.Version));
        // One stored receipt each for arrive, start and the single successful completion.
        Assert.Equal(3,await w.Read(db=>db.IdempotencyRecords.CountAsync(r=>r.ActorId==w.People["captain"].Id&&r.OperationId=="trip.cancel.internal.v1")));
        var winner=results.Single(r=>r.Status==200).Body;
        Assert.Equal(t.FinalFareMinor,Minor(winner,"finalFare"));

        // Concurrent cash confirmations with different keys: one recorded, the rest refused.
        var cash=await Task.WhenAll(Enumerable.Range(0,4).Select(_=>w.Send("captain","POST",w.T+"/cash-confirmation",version:5)));
        Assert.Single(cash,r=>r.Status==200);
        Assert.All(cash.Where(r=>r.Status!=200),r=>Assert.Equal(412,r.Status));
        t=await w.Lifecycle();
        Assert.Equal(6L,t.Version);Assert.NotNull(t.CashConfirmedAt);
        w.Clock.Now=w.Clock.Now.AddSeconds(1);
        Assert.Equal((1L,t.FinalFareMinor!.Value),await Earnings(w));
    }

    [PostgresFact]
    public async Task Two_concurrent_ratings_by_the_rider_count_once()
    {
        await using var w=await C3TripWorld.CreateAsync("racerate");
        await w.StartAsync();await w.DriveAsync();
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        var scores=new[]{5,1,4,2};
        var results=await Task.WhenAll(scores.Select(s=>w.Send("rider","POST",w.T+"/rating","{\"score\":"+s+"}")));
        Assert.Single(results,r=>r.Status==200);
        Assert.All(results.Where(r=>r.Status!=200),r=>Assert.True(r.Status==409&&r.Body.Contains("state_conflict"),$"{r.Status} {r.Body}"));
        var ratings=await w.Read(db=>db.Set<TripParticipantRating>().AsNoTracking().ToListAsync());
        Assert.Single(ratings);
        Assert.Equal(("rider",w.People["captain"].Id),(ratings[0].ActorRole,ratings[0].RecipientId));
        Assert.Equal(scores[Array.FindIndex(results,r=>r.Status==200)],ratings[0].Score);
    }

    [PostgresFact]
    public async Task A_cancellation_racing_the_completion_leaves_the_trip_completed_with_one_fare_and_no_cancellation()
    {
        await using var w=await C3TripWorld.CreateAsync("racecancel");
        await w.ArriveAsync();
        // The rider takes a cancellation quote while the captain waits at the pickup...
        var quote=JsonDocument.Parse(await w.Expect(200,"rider","POST",w.T+"/cancellation-quote","{\"reasonCode\":\"changed\"}"))
            .RootElement.GetProperty("id").GetString()!;
        // ...then the trip starts and is driven to the destination before she sends it.
        w.Clock.Now=w.Clock.Now.AddSeconds(5);
        await w.FixOk(C3TripWorld.Pickup);
        var code=JsonDocument.Parse(await w.Expect(200,"rider","GET",w.T+"/start-code")).RootElement.GetProperty("code").GetString()!;
        await w.Expect(200,"captain","POST",w.T+"/actions","{\"action\":\"start\",\"startCode\":\""+code+"\"}",3);
        await w.DriveAsync();
        var cancel="{\"action\":\"cancel\",\"reasonCode\":\"changed\",\"cancellationQuoteId\":\""+quote+"\"}";
        var results=await Task.WhenAll(w.Send("captain","POST",w.T+"/actions",C3TripWorld.Complete,4),
            w.Send("rider","POST",w.T+"/actions",cancel,4),w.Send("rider","POST",w.T+"/actions",cancel,3));
        Assert.True(results[0].Status==200,results[0].Body);
        Assert.NotEqual(200,results[1].Status);Assert.NotEqual(200,results[2].Status);
        Assert.True(results[1].Status<500&&results[2].Status<500,$"{results[1]} {results[2]}");
        var t=await w.Lifecycle();
        Assert.Equal((TripLifecycleStatus.Completed,5L),(t.Status,t.Version));
        Assert.Null(t.CancelledAt);
        Assert.Equal(t.FinalFareMinor,Minor(results[0].Body,"finalFare"));
        Assert.Equal(t.FinalFareMinor,Minor(await w.Expect(200,"rider","GET",w.T),"finalFare"));
        Assert.Null(t.CancellationQuoteId);
        // A later retry of the cancellation is still refused.
        var (late,_)=await w.Send("rider","POST",w.T+"/actions",cancel,5);
        Assert.InRange(late,400,499);
        Assert.Equal((TripLifecycleStatus.Completed,5L),((await w.Lifecycle()).Status,(await w.Lifecycle()).Version));
    }

    [PostgresFact]
    public async Task A_cancellation_racing_the_start_leaves_exactly_one_outcome()
    {
        await using var w=await C3TripWorld.CreateAsync("racestart");
        await w.ArriveAsync();
        var quote=JsonDocument.Parse(await w.Expect(200,"rider","POST",w.T+"/cancellation-quote","{\"reasonCode\":\"changed\"}"))
            .RootElement.GetProperty("id").GetString()!;
        w.Clock.Now=w.Clock.Now.AddSeconds(5);
        await w.FixOk(C3TripWorld.Pickup);
        var code=JsonDocument.Parse(await w.Expect(200,"rider","GET",w.T+"/start-code")).RootElement.GetProperty("code").GetString()!;
        var results=await Task.WhenAll(
            w.Send("captain","POST",w.T+"/actions","{\"action\":\"start\",\"startCode\":\""+code+"\"}",3),
            w.Send("rider","POST",w.T+"/actions","{\"action\":\"cancel\",\"reasonCode\":\"changed\",\"cancellationQuoteId\":\""+quote+"\"}",3));
        Assert.Single(results,r=>r.Status==200);
        Assert.All(results,r=>Assert.True(r.Status<500,$"{r.Status} {r.Body}"));
        var t=await w.Lifecycle();
        Assert.Equal(4L,t.Version);
        var meter=await w.Meter();
        if(results[0].Status==200)
        {
            Assert.Equal(TripLifecycleStatus.InProgress,t.Status);Assert.Null(t.CancelledAt);
            Assert.NotNull(meter);Assert.Null(t.CancellationQuoteId);
        }
        else
        {
            Assert.Equal(TripLifecycleStatus.Cancelled,t.Status);Assert.NotNull(t.CancelledAt);Assert.Null(t.StartedAt);
            Assert.Null(meter);Assert.Equal(Guid.Parse(quote),t.CancellationQuoteId);
        }
        Assert.Null(t.FinalFareMinor);
    }
}
