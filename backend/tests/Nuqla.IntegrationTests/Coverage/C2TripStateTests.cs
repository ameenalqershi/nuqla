using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Trips;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Round two, trip state machine: every action sent in the wrong state, with a stale version or
/// a wrong or expired start code is refused over HTTP and leaves the trip (status, version, captain),
/// its start challenge and its ratings exactly as they were; the one right action happens exactly once.</summary>
public sealed class C2TripStateTests
{
    private static string T(Guid id)=>$"/api/v1/trips/{id}";
    private const string Arrive="{\"action\":\"arrive\"}",Complete="{\"action\":\"complete\"}",NoShow="{\"action\":\"noShow\"}";
    private static string Start(string code)=>"{\"action\":\"start\",\"startCode\":\""+code+"\"}";

    private static async Task<int> FailedAttempts(C2TripWorld w,Guid trip)=>
        await w.Read(db=>db.Set<TripStartChallenge>().AsNoTracking().Where(c=>c.TripId==trip).Select(c=>c.FailedAttempts).SingleOrDefaultAsync());

    [PostgresFact]
    public async Task Captain_actions_out_of_order_are_refused_and_change_no_trip()
    {
        await using var w=await C2TripWorld.CreateAsync("order");
        var before=new Dictionary<Guid,(TripLifecycleStatus,long,Guid?)>();
        foreach(var id in new[]{w.Assigned,w.Arrived,w.Started,w.Completed})before[id]=await w.State(id);

        // Assigned: the captain cannot start or complete before arriving.
        await w.Expect(409,"captain3","POST",T(w.Assigned)+"/actions",Start("123456"),2,"invalid_trip_transition");
        await w.Expect(409,"captain3","POST",T(w.Assigned)+"/actions",Complete,2,"invalid_trip_transition");
        await w.Expect(409,"captain3","POST",T(w.Assigned)+"/actions",NoShow,2,"state_conflict");
        // Arrived: cannot arrive again or complete before starting.
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",Arrive,3,"state_conflict");
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",Complete,3,"invalid_trip_transition");
        // In progress: cannot arrive again, start again or report a no-show.
        await w.Expect(409,"captain2","POST",T(w.Started)+"/actions",Arrive,4,"state_conflict");
        await w.Expect(409,"captain2","POST",T(w.Started)+"/actions",Start("123456"),4,"invalid_trip_transition");
        await w.Expect(409,"captain2","POST",T(w.Started)+"/actions",NoShow,4,"state_conflict");
        // Completed: nothing more; neither the captain nor the rider can move it.
        await w.Expect(409,"captain","POST",T(w.Completed)+"/actions",Complete,5,"invalid_trip_transition");
        await w.Expect(409,"captain","POST",T(w.Completed)+"/actions",Arrive,5,"state_conflict");
        await w.Expect(409,"captain","POST",T(w.Completed)+"/actions",Start("123456"),5,"invalid_trip_transition");
        await w.Expect(409,"captain","POST",T(w.Completed)+"/actions",NoShow,5,"state_conflict");

        foreach(var (id,state) in before)Assert.Equal(state,await w.State(id));
        Assert.Equal(0,await w.Read(db=>db.Set<TripStartChallenge>().CountAsync()));
    }

    [PostgresFact]
    public async Task A_stale_version_is_refused_before_any_effect_and_costs_no_start_attempt()
    {
        await using var w=await C2TripWorld.CreateAsync("stale");
        var code=JsonDocument.Parse(await w.Expect(200,"rider","GET",T(w.Arrived)+"/start-code")).RootElement.GetProperty("code").GetString()!;
        var before=await w.State(w.Arrived);
        Assert.Equal(3,before.Version);

        // The right code with an old or a future version: 412, no attempt counted, no start.
        await w.Expect(412,"captain","POST",T(w.Arrived)+"/actions",Start(code),2,"version_conflict");
        await w.Expect(412,"captain","POST",T(w.Arrived)+"/actions",Start(code),4,"version_conflict");
        await w.Expect(412,"captain","POST",T(w.Completed)+"/actions",Complete,4,"version_conflict");
        Assert.Equal(before,await w.State(w.Arrived));
        Assert.Equal(0,await FailedAttempts(w,w.Arrived));
        // Staff reassignment with a stale version is refused too.
        await w.Expect(412,"owner","POST",T(w.Assigned)+"/reassign",
            "{\"captainId\":\""+w.People["captain2"].Id+"\",\"reasonCode\":\"captain_unavailable\"}",1,"version_conflict");
        Assert.Equal((TripLifecycleStatus.Assigned,2L,(Guid?)w.People["captain3"].Id),await w.State(w.Assigned));
    }

    [PostgresFact]
    public async Task A_wrong_start_code_counts_one_attempt_per_key_and_exhaustion_blocks_even_the_right_code()
    {
        await using var w=await C2TripWorld.CreateAsync("wrongcode");
        var code=JsonDocument.Parse(await w.Expect(200,"rider","GET",T(w.Arrived)+"/start-code")).RootElement.GetProperty("code").GetString()!;
        var wrong=code=="000000"?"111111":"000000";
        var key=Guid.NewGuid().ToString("N");

        // The same request retried with the same key is answered from its receipt: one attempt, not two.
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",Start(wrong),3,"start_code_invalid",key);
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",Start(wrong),3,"start_code_invalid",key);
        Assert.Equal(1,await FailedAttempts(w,w.Arrived));
        // The same key with a different code is a different request: refused, nothing counted.
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",Start(code),3,"idempotency_conflict",key);
        Assert.Equal(1,await FailedAttempts(w,w.Arrived));
        // Two more wrong codes reach the limit of three.
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",Start(wrong),3,"start_code_invalid");
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",Start(wrong),3,"start_code_invalid");
        Assert.Equal(3,await FailedAttempts(w,w.Arrived));
        // After that the right code no longer starts the trip, and the rider cannot get a new code.
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",Start(code),3,"start_code_invalid");
        await w.Expect(409,"rider","GET",T(w.Arrived)+"/start-code",code:"state_conflict");
        Assert.Equal((TripLifecycleStatus.Arrived,3L,(Guid?)w.People["captain"].Id),await w.State(w.Arrived));
        Assert.Equal(3,await FailedAttempts(w,w.Arrived));
    }

    [PostgresFact]
    public async Task An_expired_start_code_is_refused_and_a_renewed_code_starts_the_trip_exactly_once()
    {
        await using var w=await C2TripWorld.CreateAsync("expired");
        var first=JsonDocument.Parse(await w.Expect(200,"rider","GET",T(w.Arrived)+"/start-code")).RootElement.GetProperty("code").GetString()!;
        // Lifetime is 120 seconds (QualificationSettings).
        w.Clock.Now=w.Clock.Now.AddSeconds(121);
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",Start(first),3,"start_code_expired");
        Assert.Equal((TripLifecycleStatus.Arrived,3L,(Guid?)w.People["captain"].Id),await w.State(w.Arrived));
        Assert.Equal(0,await FailedAttempts(w,w.Arrived));

        await w.AtPickup("captain");
        var renewed=JsonDocument.Parse(await w.Expect(200,"rider","GET",T(w.Arrived)+"/start-code")).RootElement.GetProperty("code").GetString()!;
        var key=Guid.NewGuid().ToString("N");
        var body=await w.Expect(200,"captain","POST",T(w.Arrived)+"/actions",Start(renewed),3,key:key);
        Assert.Contains("\"status\":\"inProgress\"",body);
        // A replay with the same key returns the same trip without starting it again.
        await w.Expect(200,"captain","POST",T(w.Arrived)+"/actions",Start(renewed),3,key:key);
        Assert.Equal((TripLifecycleStatus.InProgress,4L,(Guid?)w.People["captain"].Id),await w.State(w.Arrived));
        // The consumed code cannot start it again with a new key, and the rider gets no new code.
        await w.Expect(412,"captain","POST",T(w.Arrived)+"/actions",Start(renewed),3,"version_conflict");
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",Start(renewed),4,"invalid_trip_transition");
        await w.Expect(409,"rider","GET",T(w.Arrived)+"/start-code");
        Assert.Equal((TripLifecycleStatus.InProgress,4L,(Guid?)w.People["captain"].Id),await w.State(w.Arrived));
    }

    [PostgresFact]
    public async Task A_no_show_before_the_wait_is_refused_and_leaves_the_trip_assigned()
    {
        await using var w=await C2TripWorld.CreateAsync("noshow");
        // Arrived exactly now; the wait is 120 seconds.
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",NoShow,3,"state_conflict");
        w.Clock.Now=w.Clock.Now.AddSeconds(C2TripWorld.NoShowWaitSeconds-1);
        await w.Expect(409,"captain","POST",T(w.Arrived)+"/actions",NoShow,3,"state_conflict");
        Assert.Equal((TripLifecycleStatus.Arrived,3L,(Guid?)w.People["captain"].Id),await w.State(w.Arrived));
        // No no-show was recorded and the rider can still cancel before start.
        Assert.Equal(0,await w.Read(db=>db.Set<TripLifecycle>().CountAsync(t=>t.Status==TripLifecycleStatus.NoShow)));
        await w.Expect(200,"rider","POST",T(w.Arrived)+"/cancellation-quote","{\"reasonCode\":\"changed\"}");
    }

    [PostgresFact]
    public async Task A_completed_trip_cannot_be_cancelled_reassigned_or_rated_twice()
    {
        await using var w=await C2TripWorld.CreateAsync("done");
        var before=await w.State(w.Completed);
        await w.Expect(409,"rider","POST",T(w.Completed)+"/cancellation-quote","{\"reasonCode\":\"changed\"}",code:"invalid_trip_transition");
        await w.Expect(409,"owner","POST",T(w.Completed)+"/cancellation-quote","{\"reasonCode\":\"changed\"}",code:"invalid_trip_transition");
        await w.Expect(400,"rider","POST",T(w.Completed)+"/actions","{\"action\":\"cancel\",\"reasonCode\":\"changed\"}",before.Version,"validation_failed");
        await w.Expect(409,"owner","POST",T(w.Completed)+"/reassign",
            "{\"captainId\":\""+w.People["captain2"].Id+"\",\"reasonCode\":\"captain_unavailable\"}",before.Version,"state_conflict");
        // An in-progress trip cannot be reassigned or cancelled either.
        await w.Expect(409,"owner","POST",T(w.Started)+"/reassign",
            "{\"captainId\":\""+w.People["captain3"].Id+"\",\"reasonCode\":\"captain_unavailable\"}",4,"state_conflict");
        await w.Expect(409,"rider","POST",T(w.Started)+"/cancellation-quote","{\"reasonCode\":\"changed\"}",code:"invalid_trip_transition");
        Assert.Equal(before,await w.State(w.Completed));
        Assert.Equal((TripLifecycleStatus.InProgress,4L,(Guid?)w.People["captain2"].Id),await w.State(w.Started));
        Assert.Equal(0,await w.Read(db=>db.Set<TripCancellationQuote>().CountAsync()));

        // Rating: not before completion, once per participant after it.
        await w.Expect(409,"rider","POST",T(w.Started)+"/rating","{\"score\":5}",code:"state_conflict");
        await w.Expect(409,"captain2","POST",T(w.Started)+"/rating","{\"score\":5}",code:"state_conflict");
        await w.Expect(409,"rider","POST",T(w.Arrived)+"/rating","{\"score\":5}",code:"state_conflict");
        Assert.Equal(0,await w.Read(db=>db.Set<TripParticipantRating>().CountAsync()));
        await w.Expect(200,"rider","POST",T(w.Completed)+"/rating","{\"score\":5}");
        await w.Expect(409,"rider","POST",T(w.Completed)+"/rating","{\"score\":1}",code:"state_conflict");
        await w.Expect(200,"captain","POST",T(w.Completed)+"/rating","{\"score\":4}");
        await w.Expect(409,"captain","POST",T(w.Completed)+"/rating","{\"score\":2}",code:"state_conflict");
        var ratings=await w.Read(db=>db.Set<TripParticipantRating>().AsNoTracking().OrderBy(r=>r.ActorRole).ToListAsync());
        Assert.Equal(2,ratings.Count);
        Assert.Equal(("captain",4,w.People["rider"].Id),(ratings[0].ActorRole,ratings[0].Score,ratings[0].RecipientId));
        Assert.Equal(("rider",5,w.People["captain"].Id),(ratings[1].ActorRole,ratings[1].Score,ratings[1].RecipientId));
        Assert.Equal(before,await w.State(w.Completed));
    }
}
