using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Trips;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Trips through the real host: who may read or change one, what a malformed request gets, and
/// that a refused request leaves the trip as it was.</summary>
public sealed class BTripCoverageTests
{
    [PostgresFact]
    public async Task Trip_reads_refuse_the_wrong_person_and_an_unknown_trip()
    {
        await using var w=await BWorld.CreateAsync("tripread");
        var trip=$"/api/v1/trips/{w.TripId}";var unknown=$"/api/v1/trips/{Guid.NewGuid()}";

        // Staff without the permission, and staff of another city, are refused the trip and its parts.
        foreach(var part in new[]{"","/receipt","/location"})
        {
            await w.Expect(403,"ctl0","GET",trip+part,code:"forbidden");
            await w.Expect(403,"far","GET",trip+part,code:"forbidden");
        }
        await w.Expect(403,"ctl0","GET","/api/v1/trips",code:"forbidden");
        // A rider who is not on the trip is told it does not exist; so is anyone asking for a trip that does not.
        await w.Expect(404,"rider2","GET",trip,code:"not_found");
        foreach(var part in new[]{"","/receipt","/location","/route","/start-code"})
            await w.Expect(404,"rider","GET",unknown+part,code:"not_found");
        await w.Expect(404,"captain","GET",unknown+"/financial-summary",code:"not_found");
        await w.Expect(404,"captain","POST",unknown+"/cash-confirmation",version:5,code:"not_found");

        // Staff of the trip's city with the permission read it; the rider lists it.
        var (status,body)=await w.Send("ctl","GET",trip);
        Assert.Equal(200,status);Assert.Contains(w.TripId.ToString(),body);Assert.Contains("\"displayName\":\"Test rider\"",body);
        (status,body)=await w.Send("rider","GET","/api/v1/trips");
        Assert.Equal(200,status);Assert.Contains(w.TripId.ToString(),body);
        (status,body)=await w.Send("rider2","GET","/api/v1/trips");
        Assert.Equal(200,status);Assert.DoesNotContain(w.TripId.ToString(),body);
    }

    [PostgresFact]
    public async Task Refused_trip_changes_leave_the_trip_unchanged()
    {
        await using var w=await BWorld.CreateAsync("tripwrite");
        var trip=$"/api/v1/trips/{w.TripId}";var unknown=$"/api/v1/trips/{Guid.NewGuid()}";
        var before=await w.Trip();
        const string cancel="{\"action\":\"cancel\",\"reasonCode\":\"changed\"}";

        // transitionTrip
        await w.Expect(403,"ctl0","POST",trip+"/actions",cancel,before.Version,"forbidden");
        await w.Expect(400,"rider","POST",trip+"/actions","{}",before.Version,"validation_failed");
        await w.Expect(400,"rider","POST",trip+"/actions","{\"action\":\"fly\"}",before.Version,"validation_failed");
        await w.Expect(400,"rider","POST",trip+"/actions","[1]",before.Version,"validation_failed");
        await w.Expect(404,"captain","POST",unknown+"/actions","{\"action\":\"arrive\"}",1,"not_found");
        await w.Expect(404,"rider","POST",unknown+"/actions","{\"action\":\"cancel\",\"reasonCode\":\"changed\",\"cancellationQuoteId\":\""+Guid.NewGuid()+"\"}",1,"not_found");
        // quoteCancellation
        await w.Expect(403,"ctl0","POST",trip+"/cancellation-quote","{\"reasonCode\":\"changed\"}",code:"forbidden");
        await w.Expect(403,"far","POST",trip+"/cancellation-quote","{\"reasonCode\":\"changed\"}",code:"forbidden");
        await w.Expect(400,"rider","POST",trip+"/cancellation-quote","{}",code:"validation_failed");
        await w.Expect(400,"rider","POST",trip+"/cancellation-quote","\"changed\"",code:"validation_failed");
        await w.Expect(404,"rider","POST",unknown+"/cancellation-quote","{\"reasonCode\":\"changed\"}",code:"not_found");
        // rateTrip: staff may not rate, a score out of range is refused, an unknown trip is not found.
        await w.Expect(403,"ctl","POST",trip+"/rating","{\"score\":5}",code:"forbidden");
        await w.Expect(400,"rider","POST",trip+"/rating","{\"score\":9}",code:"validation_failed");
        await w.Expect(400,"rider","POST",trip+"/rating","{\"score\":0}",code:"validation_failed");
        await w.Expect(400,"rider","POST",trip+"/rating","{}",code:"validation_failed");
        await w.Expect(404,"rider","POST",unknown+"/rating","{\"score\":5}",code:"not_found");
        await w.Expect(404,"rider2","POST",trip+"/rating","{\"score\":5}",code:"not_found");
        // createTripContact
        await w.Expect(400,"rider","POST",trip+"/contact","{}",code:"validation_failed");
        await w.Expect(400,"rider","POST",trip+"/contact","{\"party\":\"nobody\"}",code:"validation_failed");
        await w.Expect(404,"rider","POST",unknown+"/contact","{\"party\":\"captain\"}",code:"not_found");
        await w.Expect(404,"owner","POST",unknown+"/contact","{\"party\":\"captain\"}",code:"not_found");
        // reassignTrip
        await w.Expect(400,"ctl","POST",trip+"/reassign","{}",before.Version,"validation_failed");
        await w.Expect(400,"ctl","POST",trip+"/reassign","{\"captainId\":\"nope\",\"reasonCode\":\"captain_unavailable\"}",before.Version,"validation_failed");
        // shareTrip / revokeShare
        await w.Expect(404,"rider","POST",unknown+"/share",code:"not_found");
        await w.Expect(404,"rider2","POST",trip+"/share",code:"not_found");
        await w.Expect(403,"ctl","DELETE",trip+"/share",code:"forbidden");
        await w.Expect(403,"ctl","POST",trip+"/share",code:"forbidden");
        // bookTrip
        await w.Expect(400,"rider","POST","/api/v1/trips","{}",code:"validation_failed");
        await w.Expect(400,"rider","POST","/api/v1/trips","\"x\"",code:"validation_failed");

        var after=await w.Trip();
        Assert.Equal((before.Status,before.Version,before.CaptainId),(after.Status,after.Version,after.CaptainId));
        Assert.Equal(TripLifecycleStatus.InProgress,after.Status);
        Assert.Equal(0,await w.Read(db=>db.Set<TripParticipantRating>().CountAsync()));
        Assert.Equal(0,await w.Read(db=>db.Set<TripShareGrant>().CountAsync()));
    }
}
