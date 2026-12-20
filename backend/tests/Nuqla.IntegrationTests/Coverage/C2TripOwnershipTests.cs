using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Trips;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Round two, trip ownership: a captain or rider who is not on a trip cannot act on it, read it,
/// track it, share it or rate it; a suspended captain or rider cannot act at all. Every refusal is read
/// back in the database to show nothing changed.</summary>
public sealed class C2TripOwnershipTests
{
    private static string T(Guid id)=>$"/api/v1/trips/{id}";

    [PostgresFact]
    public async Task Another_captain_cannot_act_on_track_or_rate_a_trip_that_is_not_his()
    {
        await using var w=await C2TripWorld.CreateAsync("capown");
        var states=new[]{w.Assigned,w.Arrived,w.Started,w.Completed}.ToDictionary(id=>id,id=>w.State(id).Result);
        var code=System.Text.Json.JsonDocument.Parse(await w.Expect(200,"rider","GET",T(w.Arrived)+"/start-code"))
            .RootElement.GetProperty("code").GetString()!;

        // captain2 (owner of the in-progress trip) against captain's arrived and completed trips.
        await w.Expect(404,"captain2","POST",T(w.Arrived)+"/actions","{\"action\":\"start\",\"startCode\":\""+code+"\"}",3,"not_found");
        await w.Expect(404,"captain2","POST",T(w.Arrived)+"/actions","{\"action\":\"noShow\"}",3,"not_found");
        await w.Expect(404,"captain2","POST",T(w.Assigned)+"/actions","{\"action\":\"arrive\"}",2,"not_found");
        await w.Expect(404,"captain2","POST",T(w.Completed)+"/rating","{\"score\":1}",code:"not_found");
        await w.Expect(404,"captain2","POST",T(w.Completed)+"/cash-confirmation",version:5,code:"not_found");
        // captain against captain2's in-progress trip.
        await w.Expect(404,"captain","POST",T(w.Started)+"/actions","{\"action\":\"complete\"}",4,"not_found");
        foreach(var part in new[]{"","/location","/route","/receipt","/financial-summary"})
            await w.Expect(404,"captain","GET",T(w.Started)+part,code:"not_found");
        await w.Expect(404,"captain","POST",T(w.Started)+"/share",code:"not_found");
        await w.Expect(404,"captain","POST",T(w.Started)+"/contact","{\"party\":\"rider\"}",code:"not_found");
        // A captain is never handed the rider's start code, his own trip or not.
        await w.Expect(403,"captain","GET",T(w.Arrived)+"/start-code",code:"forbidden");
        await w.Expect(403,"captain2","GET",T(w.Arrived)+"/start-code",code:"forbidden");
        // captain's trip list holds his trips only.
        var (status,list)=await w.Send("captain","GET","/api/v1/trips");
        Assert.Equal(200,status);
        Assert.Contains(w.Arrived.ToString(),list);Assert.DoesNotContain(w.Started.ToString(),list);Assert.DoesNotContain(w.Assigned.ToString(),list);

        foreach(var (id,state) in states)Assert.Equal(state,await w.State(id));
        Assert.Equal(0,await w.Read(db=>db.Set<TripParticipantRating>().CountAsync()));
        Assert.Equal(0,await w.Read(db=>db.Set<TripShareGrant>().CountAsync()));
        Assert.Equal(0,await w.Read(db=>db.Set<TripStartChallenge>().Where(c=>c.FailedAttempts>0).CountAsync()));
    }

    [PostgresFact]
    public async Task Another_rider_cannot_read_cancel_share_or_rate_a_trip_that_is_not_hers()
    {
        await using var w=await C2TripWorld.CreateAsync("rideown");
        var states=new[]{w.Assigned,w.Arrived,w.Started,w.Completed}.ToDictionary(id=>id,id=>w.State(id).Result);
        foreach(var trip in new[]{w.Assigned,w.Started,w.Completed})
            foreach(var part in new[]{"","/location","/route","/receipt","/start-code"})
                await w.Expect(404,"rider2","GET",T(trip)+part,code:"not_found");
        await w.Expect(404,"rider2","POST",T(w.Assigned)+"/cancellation-quote","{\"reasonCode\":\"changed\"}",code:"not_found");
        await w.Expect(404,"rider2","POST",T(w.Assigned)+"/actions",
            "{\"action\":\"cancel\",\"reasonCode\":\"changed\",\"cancellationQuoteId\":\""+Guid.NewGuid()+"\"}",2,"not_found");
        await w.Expect(404,"rider2","POST",T(w.Started)+"/share",code:"not_found");
        await w.Expect(404,"rider2","POST",T(w.Completed)+"/rating","{\"score\":1}",code:"not_found");
        await w.Expect(404,"rider2","POST",T(w.Started)+"/contact","{\"party\":\"captain\"}",code:"not_found");
        var (status,list)=await w.Send("rider2","GET","/api/v1/trips");
        Assert.Equal(200,status);Assert.DoesNotContain(w.Started.ToString(),list);Assert.DoesNotContain(w.Completed.ToString(),list);

        // The rider's own cancellation quote cannot be spent by another rider either.
        var quote=System.Text.Json.JsonDocument.Parse(await w.Expect(200,"rider","POST",T(w.Assigned)+"/cancellation-quote","{\"reasonCode\":\"changed\"}"))
            .RootElement.GetProperty("id").GetString()!;
        await w.Expect(404,"rider2","POST",T(w.Assigned)+"/actions",
            "{\"action\":\"cancel\",\"reasonCode\":\"changed\",\"cancellationQuoteId\":\""+quote+"\"}",2,"not_found");

        foreach(var (id,state) in states)Assert.Equal(state,await w.State(id));
        Assert.Equal(0,await w.Read(db=>db.Set<TripParticipantRating>().CountAsync()));
        Assert.Equal(0,await w.Read(db=>db.Set<TripShareGrant>().CountAsync()));
    }

    /// <summary>revokeShare is deliberately trip-agnostic (TripShareService.RevokeAsync: "No trip check: a captain
    /// who left the trip may still stop a link they made") and only touches the caller's own links, so another
    /// rider gets 204 but the owner's link stays live.</summary>
    [PostgresFact]
    public async Task Another_riders_revoke_answers_204_but_cannot_end_the_owners_share_link()
    {
        await using var w=await C2TripWorld.CreateAsync("share");
        var url=System.Text.Json.JsonDocument.Parse(await w.Expect(200,"rider","POST",T(w.Started)+"/share"))
            .RootElement.GetProperty("url").GetString()!;
        var token=url[(url.IndexOf('#')+1)..];
        await w.Expect(204,"rider2","DELETE",T(w.Started)+"/share");
        await w.Expect(204,"captain","DELETE",T(w.Started)+"/share");
        var grant=await w.Read(db=>db.Set<TripShareGrant>().AsNoTracking().SingleAsync());
        Assert.Null(grant.RevokedAt);Assert.Equal(w.People["rider"].Id,grant.IssuerId);
        await w.Expect(200,"anon","GET","/api/v1/shared-trip?token="+token);
        // The owner's revoke ends it, once.
        await w.Expect(204,"rider","DELETE",T(w.Started)+"/share");
        Assert.NotNull((await w.Read(db=>db.Set<TripShareGrant>().AsNoTracking().SingleAsync())).RevokedAt);
        var (status,_)=await w.Send("anon","GET","/api/v1/shared-trip?token="+token);
        Assert.NotEqual(200,status);
    }

    [PostgresFact]
    public async Task A_suspended_captain_or_rider_cannot_act_on_their_own_trip()
    {
        await using var w=await C2TripWorld.CreateAsync("suspended");
        var states=new[]{w.Assigned,w.Arrived,w.Started,w.Completed}.ToDictionary(id=>id,id=>w.State(id).Result);
        var code=System.Text.Json.JsonDocument.Parse(await w.Expect(200,"rider","GET",T(w.Arrived)+"/start-code"))
            .RootElement.GetProperty("code").GetString()!;
        await w.Suspend("captain");
        await w.Suspend("rider");
        // The right code, the right version, the trip's own captain: refused because he is suspended.
        await w.Expect(401,"captain","POST",T(w.Arrived)+"/actions","{\"action\":\"start\",\"startCode\":\""+code+"\"}",3);
        await w.Expect(401,"captain","POST",T(w.Completed)+"/rating","{\"score\":5}");
        await w.Expect(401,"captain","GET",T(w.Arrived));
        await w.Expect(401,"rider","POST",T(w.Arrived)+"/cancellation-quote","{\"reasonCode\":\"changed\"}");
        await w.Expect(401,"rider","POST",T(w.Completed)+"/rating","{\"score\":5}");
        await w.Expect(401,"rider","POST",T(w.Started)+"/share");
        await w.Expect(401,"rider","GET",T(w.Arrived)+"/start-code");
        foreach(var (id,state) in states)Assert.Equal(state,await w.State(id));
        Assert.Equal(0,await w.Read(db=>db.Set<TripParticipantRating>().CountAsync()));
        Assert.Equal(0,await w.Read(db=>db.Set<TripShareGrant>().CountAsync()));
        Assert.Equal(0,await w.Read(db=>db.Set<TripCancellationQuote>().CountAsync()));
        Assert.Equal(0,await w.Read(db=>db.Set<TripStartChallenge>().Where(c=>c.FailedAttempts>0||c.ConsumedAt!=null).CountAsync()));
    }
}
