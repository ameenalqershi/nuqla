using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Two cities on one real host: the B world's city (staff "ctl") and a second city
/// (staff "far"), each with its own zone, tariff, started trip, rider and registered captain, plus
/// a staff member with every permission and no city ("nocity"). The owner covers every city.
/// Fixture people are invented.</summary>
internal sealed class B2Cities
{
    public required BWorld W { get; init; }
    public required Guid Zone2 { get; init; }
    public required Guid Tariff1 { get; init; }
    public required Guid Tariff2 { get; init; }
    public required Guid Trip2 { get; init; }
    public Guid Trip1 => W.TripId;
    public Guid Rider1 => W.People["rider"].Id;
    public Guid Rider2 => W.People["rider2"].Id;
    public Guid Captain1 => W.People["captain"].Id;
    public Guid Captain2 => W.People["captain2"].Id;

    public static async Task<B2Cities> CreateAsync(BWorld w)
    {
        var now=DateTimeOffset.UtcNow.AddMinutes(-20);
        var zone2=Guid.NewGuid();var trip2=Guid.NewGuid();
        Guid tariff1,tariff2;
        await using(var db=w.Db())
        {
            await using(var unit=await new EfUnitOfWork(db).BeginAsync("b2-cities",default))
            {
                new ZoneRepository(db).Add(new(zone2,w.Elsewhere,"Zone B",[new(14.2,43.1),new(14.2,43.4),new(14.5,43.4),new(14.5,43.1)],true,10_000,1));
                await unit.CommitAsync(default);
            }
            tariff1=(await db.Set<FareTariff>().SingleAsync(t=>t.ZoneId==w.Zone)).Id;
            var tariff=new FareTariff(Guid.NewGuid(),zone2,Guid.NewGuid(),1,100_000,0,0,0,0,10_000,1000,now,true);
            tariff2=tariff.Id;
            db.Add(tariff);
            var rider2=w.People["rider2"].Id;var captain2=w.People["captain2"].Id;
            var quote=FareCalculator.Issue(rider2,Guid.NewGuid(),Guid.NewGuid(),zone2,tariff.CategoryId,4,1500,90,false,tariff,now,TimeSpan.FromMinutes(5));
            quote.BindRouteEvidence(new(zone2,1,10_000,zone2,1,10_000,1,14.35,43.2,14.4,43.3,now));
            db.Add(new FareQuotePresentation(quote,new(new(quote.PickupId,"Pickup","Pickup",14.35,43.2),
                new(quote.DestinationId,"Destination","Destination",14.4,43.3),"Economy",35,60)));
            quote.MarkConsumed(trip2,now.AddSeconds(1));
            var trip=TripLifecycle.CreateSearching(trip2,rider2,InitialCashPolicy.MethodId,quote);
            trip.Assign(1,captain2,Guid.NewGuid(),now.AddSeconds(2));
            trip.MarkArrived(2,captain2,now.AddSeconds(3));trip.MarkStarted(3,captain2,now.AddSeconds(4));
            db.AddRange(quote,trip);
            db.Add(new CaptainRegistrationRecord(w.People["captain"].Id,w.City,now));
            db.Add(new CaptainRegistrationRecord(captain2,w.Elsewhere,now));
            var nocity=new UserAccount(Guid.NewGuid(),"admin:nocity"+Guid.NewGuid().ToString("N")[..6],"control",now);
            nocity.UpdateProfile("Staff nocity","nocity"+Guid.NewGuid().ToString("N")[..6]+"@example.test",null);
            nocity.SetPermissions(OperationAuthorization.AllControlPermissions());
            db.Add(nocity);
            w.People["nocity"]=nocity;
            await db.SaveChangesAsync();
        }
        await using(var scope=w.Factory.Services.CreateAsyncScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            var sessions=scope.ServiceProvider.GetRequiredService<SessionService>();
            var account=await db.Set<UserAccount>().SingleAsync(x=>x.Id==w.People["nocity"].Id);
            var client=w.Factory.CreateClient();
            client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",sessions.Create(account).AccessToken);
            w.Clients["nocity"]=client;
            await db.SaveChangesAsync();
        }
        return new B2Cities{W=w,Zone2=zone2,Tariff1=tariff1,Tariff2=tariff2,Trip2=trip2};
    }

    public async Task<string> Ok(string who,string method,string path,string? json=null,long? version=null)
    {
        var (s,body)=await W.Send(who,method,path,json,version);
        Assert.True(s is >=200 and <300,$"{who} {method} {path} {json}: expected 2xx, got {s} {body}");
        return body;
    }

    /// <summary>Refused: 403 or 404, never a 2xx and never a 500.</summary>
    public async Task Refused(string who,string method,string path,string? json=null,long? version=null)
    {
        var (s,body)=await W.Send(who,method,path,json,version);
        Assert.True(s is 403 or 404,$"{who} {method} {path} {json}: expected 403/404, got {s} {body}");
    }

    public static long Version(string json)
    {
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        if(root.TryGetProperty("version",out var v))return v.GetInt64();
        foreach(var p in root.EnumerateObject())
            if(p.Value.ValueKind==JsonValueKind.Object&&p.Value.TryGetProperty("version",out var inner))return inner.GetInt64();
        throw new Xunit.Sdk.XunitException("no version in "+json);
    }

    public static Guid Id(string json)
    {
        using var doc=JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>Sees exactly the expected ids among the given ones.</summary>
    public static void Sees(string body,IEnumerable<Guid> visible,IEnumerable<Guid> hidden,string what)
    {
        foreach(var id in visible)Assert.True(body.Contains(id.ToString(),StringComparison.OrdinalIgnoreCase),$"{what}: {id} missing from {body}");
        foreach(var id in hidden)Assert.False(body.Contains(id.ToString(),StringComparison.OrdinalIgnoreCase),$"{what}: {id} leaked in {body}");
    }
}

/// <summary>City scope for staff: a staff member of one city, even with every permission, neither sees,
/// reads nor changes another city's trips, riders, captains, pricing rules, incidents or tickets; a staff
/// member without a city sees nothing scoped; the owner sees both cities.</summary>
public sealed class B2CityScopeTests
{
    [PostgresFact]
    public async Task Trips_of_another_city_are_neither_listed_read_nor_changed()
    {
        await using var w=await BWorld.CreateAsync("b2trips");
        var c=await B2Cities.CreateAsync(w);
        B2Cities.Sees(await c.Ok("ctl","GET","/api/v1/trips?limit=100"),[c.Trip1],[c.Trip2],"ctl trips");
        B2Cities.Sees(await c.Ok("far","GET","/api/v1/trips?limit=100"),[c.Trip2],[c.Trip1],"far trips");
        B2Cities.Sees(await c.Ok("owner","GET","/api/v1/trips?limit=100"),[c.Trip1,c.Trip2],[],"owner trips");
        // Asking for the other city by filter does not widen the scope.
        B2Cities.Sees(await c.Ok("ctl","GET",$"/api/v1/trips?limit=100&cityId={w.Elsewhere}"),[],[c.Trip2],"ctl filtered");
        B2Cities.Sees(await c.Ok("ctl","GET",$"/api/v1/trips?limit=100&riderId={c.Rider2}"),[],[c.Trip2],"ctl by rider");

        foreach(var part in new[]{"","/receipt","/location","/route","/events","/candidates"})
            await c.Refused("ctl","GET",$"/api/v1/trips/{c.Trip2}"+part);
        await c.Ok("far","GET",$"/api/v1/trips/{c.Trip2}");
        await c.Ok("owner","GET",$"/api/v1/trips/{c.Trip2}");

        var before=await w.Read(db=>db.Set<TripLifecycle>().AsNoTracking().SingleAsync(t=>t.Id==c.Trip2));
        await c.Refused("ctl","POST",$"/api/v1/trips/{c.Trip2}/actions","{\"action\":\"cancel\",\"reasonCode\":\"changed\",\"cancellationQuoteId\":\""+Guid.NewGuid()+"\"}",before.Version);
        await c.Refused("ctl","POST",$"/api/v1/trips/{c.Trip2}/cancellation-quote","{\"reasonCode\":\"changed\"}");
        await c.Refused("ctl","POST",$"/api/v1/trips/{c.Trip2}/reassign","{\"captainId\":\""+c.Captain1+"\",\"reasonCode\":\"captain_unavailable\"}",before.Version);
        var after=await w.Read(db=>db.Set<TripLifecycle>().AsNoTracking().SingleAsync(t=>t.Id==c.Trip2));
        Assert.Equal(before.Version,after.Version);Assert.Equal(before.Status,after.Status);Assert.Equal(before.CaptainId,after.CaptainId);
    }

    [PostgresFact]
    public async Task Staff_find_trips_by_reference_person_phone_and_place_within_their_scope()
    {
        await using var w=await BWorld.CreateAsync("b2tripsearch");
        var c=await B2Cities.CreateAsync(w);
        string Find(string text)=>"/api/v1/trips?limit=100&query="+Uri.EscapeDataString(text);
        B2Cities.Sees(await c.Ok("owner","GET",Find("other RIDER")),[c.Trip2],[c.Trip1],"rider name");
        B2Cities.Sees(await c.Ok("owner","GET",Find("Other captain")),[c.Trip2],[c.Trip1],"captain name");
        B2Cities.Sees(await c.Ok("owner","GET",Find("Test")),[c.Trip1],[c.Trip2],"both names of trip 1");
        B2Cities.Sees(await c.Ok("owner","GET",Find("#NU-"+c.Trip2.ToString("N")[..8].ToUpperInvariant())),[c.Trip2],[c.Trip1],"reference as shown");
        B2Cities.Sees(await c.Ok("owner","GET",Find(c.Trip1.ToString("N")[..6])),[c.Trip1],[c.Trip2],"reference start");
        B2Cities.Sees(await c.Ok("owner","GET",Find("destin")),[c.Trip1,c.Trip2],[],"place");
        var phone=new string(w.People["rider2"].Phone.Where(char.IsAsciiDigit).ToArray());
        B2Cities.Sees(await c.Ok("owner","GET",Find(phone[^7..])),[c.Trip2],[c.Trip1],"rider phone");
        // Search narrows the scope, never widens it, and works with the other filters.
        B2Cities.Sees(await c.Ok("ctl","GET",Find("Other rider")),[],[c.Trip2],"another city's rider");
        B2Cities.Sees(await c.Ok("owner","GET",Find("Test")+"&status=completed"),[],[c.Trip1,c.Trip2],"with a status");
        B2Cities.Sees(await c.Ok("owner","GET",Find("100%_\\")),[],[c.Trip1,c.Trip2],"wildcards are letters");
        var (status,_)=await w.Send("owner","GET",Find(new string('a',81)));
        Assert.Equal(400,status);
    }

    [PostgresFact]
    public async Task Riders_of_another_city_are_neither_listed_read_nor_suspended()
    {
        await using var w=await BWorld.CreateAsync("b2riders");
        var c=await B2Cities.CreateAsync(w);
        B2Cities.Sees(await c.Ok("ctl","GET","/api/v1/riders?limit=100"),[c.Rider1],[c.Rider2],"ctl riders");
        B2Cities.Sees(await c.Ok("far","GET","/api/v1/riders?limit=100"),[c.Rider2],[c.Rider1],"far riders");
        B2Cities.Sees(await c.Ok("owner","GET","/api/v1/riders?limit=100"),[c.Rider1,c.Rider2],[],"owner riders");
        B2Cities.Sees(await c.Ok("ctl","GET",$"/api/v1/riders?limit=100&cityId={w.Elsewhere}"),[],[c.Rider2],"ctl filtered riders");
        await c.Refused("ctl","GET",$"/api/v1/riders/{c.Rider2}");
        await c.Refused("ctl","GET",$"/api/v1/riders/{c.Rider2}/wallet");
        await c.Ok("far","GET",$"/api/v1/riders/{c.Rider2}");

        await c.Refused("ctl","POST",$"/api/v1/riders/{c.Rider2}/account-actions","{\"action\":\"suspend\",\"reasonCode\":\"misconduct\",\"notes\":\"test\"}",1);
        var rider=await w.Read(db=>db.Set<UserAccount>().AsNoTracking().SingleAsync(a=>a.Id==c.Rider2));
        Assert.Equal("active",rider.Status);
    }

    [PostgresFact]
    public async Task Captains_of_another_city_are_neither_listed_read_nor_suspended()
    {
        await using var w=await BWorld.CreateAsync("b2captains");
        var c=await B2Cities.CreateAsync(w);
        B2Cities.Sees(await c.Ok("ctl","GET","/api/v1/captains?limit=100"),[c.Captain1],[c.Captain2],"ctl captains");
        B2Cities.Sees(await c.Ok("far","GET","/api/v1/captains?limit=100"),[c.Captain2],[c.Captain1],"far captains");
        B2Cities.Sees(await c.Ok("owner","GET","/api/v1/captains?limit=100"),[c.Captain1,c.Captain2],[],"owner captains");
        B2Cities.Sees(await c.Ok("ctl","GET",$"/api/v1/captains?limit=100&cityId={w.Elsewhere}"),[],[c.Captain2],"ctl filtered captains");
        await c.Refused("ctl","GET",$"/api/v1/captains/{c.Captain2}");
        await c.Refused("ctl","GET",$"/api/v1/captains/{c.Captain2}/documents");
        var own=await c.Ok("far","GET",$"/api/v1/captains/{c.Captain2}");

        await c.Refused("ctl","POST",$"/api/v1/captains/{c.Captain2}/account-actions","{\"action\":\"suspend\",\"reasonCode\":\"misconduct\",\"notes\":\"test\"}",B2Cities.Version(own));
        await c.Refused("ctl","POST",$"/api/v1/captains/{c.Captain2}/decision","{\"decision\":\"approve\"}",B2Cities.Version(own));
        var captain=await w.Read(db=>db.Set<UserAccount>().AsNoTracking().SingleAsync(a=>a.Id==c.Captain2));
        Assert.Equal("active",captain.Status);
        Assert.Equal(B2Cities.Version(own),B2Cities.Version(await c.Ok("far","GET",$"/api/v1/captains/{c.Captain2}")));
    }

    [PostgresFact]
    public async Task Pricing_rules_of_another_city_are_not_listed()
    {
        await using var w=await BWorld.CreateAsync("b2pricelist");
        var c=await B2Cities.CreateAsync(w);
        B2Cities.Sees(await c.Ok("ctl","GET","/api/v1/pricing-rules?limit=100"),[c.Tariff1],[c.Tariff2],"ctl pricing");
        B2Cities.Sees(await c.Ok("far","GET","/api/v1/pricing-rules?limit=100"),[c.Tariff2],[c.Tariff1],"far pricing");
        var (s,body)=await w.Send("nocity","GET","/api/v1/pricing-rules?limit=100");
        Assert.True(s==403||s==200&&!body.Contains(c.Tariff1.ToString())&&!body.Contains(c.Tariff2.ToString()),$"nocity pricing: {s} {body}");
    }

    [PostgresFact]
    public async Task A_tariff_of_another_city_granted_for_a_change_is_listed_to_its_editor()
    {
        await using var w=await BWorld.CreateAsync("b2pricegrant");
        var c=await B2Cities.CreateAsync(w);
        await using(var db=w.Db())
        {
            db.Add(new ResourceGrant(w.People["ctl"].Id,"prc-01.updatePricing","tariff",c.Tariff2,w.People["owner"].Id,DateTimeOffset.UtcNow.AddMinutes(-1)));
            await db.SaveChangesAsync();
        }
        B2Cities.Sees(await c.Ok("ctl","GET","/api/v1/pricing-rules?limit=100"),[c.Tariff1,c.Tariff2],[],"ctl pricing with a grant");
        B2Cities.Sees(await c.Ok("far","GET","/api/v1/pricing-rules?limit=100"),[c.Tariff2],[c.Tariff1],"far pricing");
    }

    [PostgresFact]
    public async Task Owner_lists_the_pricing_rules_of_both_cities()
    {
        await using var w=await BWorld.CreateAsync("b2priceowner");
        var c=await B2Cities.CreateAsync(w);
        B2Cities.Sees(await c.Ok("owner","GET","/api/v1/pricing-rules?limit=100"),[c.Tariff1,c.Tariff2],[],"owner pricing");
    }

    [PostgresFact]
    public async Task Pricing_rules_of_another_city_cannot_be_changed_or_proposed()
    {
        await using var w=await BWorld.CreateAsync("b2pricing");
        var c=await B2Cities.CreateAsync(w);
        const string price="{\"baseFare\":{\"minorUnits\":1,\"currency\":\"YER\"},\"perKm\":{\"minorUnits\":1,\"currency\":\"YER\"},\"perMinute\":{\"minorUnits\":1,\"currency\":\"YER\"},\"minimumFare\":{\"minorUnits\":1,\"currency\":\"YER\"},\"waitingPerMinute\":{\"minorUnits\":1,\"currency\":\"YER\"},\"peakMultiplierBasisPoints\":10000,\"commissionBasisPoints\":0,\"effectiveFrom\":\"2027-01-01T00:00:00Z\",\"enabled\":false}";
        var before=await w.Read(db=>db.Set<FareTariff>().AsNoTracking().SingleAsync(t=>t.Id==c.Tariff2));
        foreach(var who in new[]{"ctl","nocity"})
        {
            await c.Refused(who,"PUT",$"/api/v1/pricing-rules/{c.Tariff2}",price,before.Version);
            await c.Refused(who,"POST",$"/api/v1/pricing-rules/{c.Tariff2}/approval-requests",price,before.Version);
        }
        var after=await w.Read(db=>db.Set<FareTariff>().AsNoTracking().SingleAsync(t=>t.Id==c.Tariff2));
        Assert.Equal(JsonSerializer.Serialize(before),JsonSerializer.Serialize(after));
        Assert.Equal(1,await w.Read(db=>db.Set<FareTariff>().AsNoTracking().CountAsync(t=>t.ZoneId==c.Zone2)));
        Assert.Equal(0,await w.Read(db=>db.Set<ChangeProposal>().CountAsync()));
    }

    [PostgresFact]
    public async Task Incidents_of_another_city_are_neither_listed_counted_read_nor_decided()
    {
        await using var w=await BWorld.CreateAsync("b2incidents");
        var c=await B2Cities.CreateAsync(w);
        var mine=B2Cities.Id(await c.Ok("rider","POST","/api/v1/incidents","{\"tripId\":\""+c.Trip1+"\",\"category\":\"sos\",\"description\":\"test one\"}"));
        var theirs=B2Cities.Id(await c.Ok("rider2","POST","/api/v1/incidents","{\"tripId\":\""+c.Trip2+"\",\"category\":\"sos\",\"description\":\"test two\"}"));
        B2Cities.Sees(await c.Ok("ctl","GET","/api/v1/incidents?limit=100"),[mine],[theirs],"ctl incidents");
        B2Cities.Sees(await c.Ok("far","GET","/api/v1/incidents?limit=100"),[theirs],[mine],"far incidents");
        B2Cities.Sees(await c.Ok("owner","GET","/api/v1/incidents?limit=100"),[mine,theirs],[],"owner incidents");
        // Totals count only the staff member's city.
        Assert.Equal(1,Sos(await c.Ok("ctl","GET","/api/v1/incidents/summary")));
        Assert.Equal(1,Sos(await c.Ok("far","GET","/api/v1/incidents/summary")));
        Assert.Equal(2,Sos(await c.Ok("owner","GET","/api/v1/incidents/summary")));

        await c.Refused("ctl","GET",$"/api/v1/incidents/{theirs}");
        var before=await w.Read(db=>db.Set<Incident>().AsNoTracking().SingleAsync(i=>i.Id==theirs));
        await c.Refused("ctl","POST",$"/api/v1/incidents/{theirs}/decision","{\"decision\":\"investigate\",\"reasonCode\":\"under_review\"}",before.Version);
        await c.Refused("ctl","POST",$"/api/v1/incidents/{theirs}/decision","{\"decision\":\"resolve\",\"reasonCode\":\"handled\",\"notes\":\"test\"}",before.Version);
        var after=await w.Read(db=>db.Set<Incident>().AsNoTracking().SingleAsync(i=>i.Id==theirs));
        Assert.Equal(before.Version,after.Version);Assert.Equal(before.Status,after.Status);Assert.Equal(before.AssignedStaffId,after.AssignedStaffId);
        // The other city's staff may decide it, once.
        await c.Ok("far","POST",$"/api/v1/incidents/{theirs}/decision","{\"decision\":\"investigate\",\"reasonCode\":\"under_review\"}",before.Version);
        Assert.Equal(before.Version+1,(await w.Read(db=>db.Set<Incident>().AsNoTracking().SingleAsync(i=>i.Id==theirs))).Version);
    }

    private static int Sos(string json)
    {
        using var doc=JsonDocument.Parse(json);
        foreach(var p in doc.RootElement.EnumerateObject())
            if(p.Name.Contains("sos",StringComparison.OrdinalIgnoreCase)&&p.Value.ValueKind==JsonValueKind.Number)return p.Value.GetInt32();
        throw new Xunit.Sdk.XunitException("no sos count in "+json);
    }

    [PostgresFact]
    public async Task Tickets_of_another_city_trip_are_neither_listed_read_nor_updated()
    {
        await using var w=await BWorld.CreateAsync("b2tickets");
        var c=await B2Cities.CreateAsync(w);
        var mine=B2Cities.Id(await c.Ok("rider","POST","/api/v1/tickets","{\"subject\":\"Test\",\"category\":\"trip\",\"message\":\"test one\",\"tripId\":\""+c.Trip1+"\"}"));
        var theirs=B2Cities.Id(await c.Ok("rider2","POST","/api/v1/tickets","{\"subject\":\"Test\",\"category\":\"trip\",\"message\":\"test two\",\"tripId\":\""+c.Trip2+"\"}"));
        B2Cities.Sees(await c.Ok("ctl","GET","/api/v1/tickets?limit=100"),[mine],[theirs],"ctl tickets");
        B2Cities.Sees(await c.Ok("far","GET","/api/v1/tickets?limit=100"),[theirs],[mine],"far tickets");
        B2Cities.Sees(await c.Ok("owner","GET","/api/v1/tickets?limit=100"),[mine,theirs],[],"owner tickets");
        B2Cities.Sees(await c.Ok("ctl","GET",$"/api/v1/tickets?limit=100&requesterId={c.Rider2}"),[],[theirs],"ctl by requester");

        await c.Refused("ctl","GET",$"/api/v1/tickets/{theirs}");
        var before=await w.Read(db=>db.Set<SupportTicket>().AsNoTracking().SingleAsync(t=>t.Id==theirs));
        await c.Refused("ctl","PUT",$"/api/v1/tickets/{theirs}","{\"status\":\"inProgress\"}",before.Version);
        await c.Refused("ctl","POST",$"/api/v1/tickets/{theirs}/messages","{\"body\":\"test reply\"}");
        await c.Refused("ctl","POST",$"/api/v1/tickets/{theirs}/close","{\"reasonCode\":\"resolved\",\"notes\":\"test\"}",before.Version);
        var after=await w.Read(db=>db.Set<SupportTicket>().AsNoTracking().SingleAsync(t=>t.Id==theirs));
        Assert.Equal(before.Version,after.Version);Assert.Equal(before.Status,after.Status);Assert.Equal(before.Messages.Count,after.Messages.Count);
    }

    [PostgresFact]
    public async Task A_rider_ticket_without_a_trip_is_open_to_every_city_by_design()
    {
        await using var w=await BWorld.CreateAsync("b2tripless");
        var c=await B2Cities.CreateAsync(w);
        // StaffScope.Tickets: a rider has no city, so a rider ticket without a trip reaches every city's support.
        var open=B2Cities.Id(await c.Ok("rider2","POST","/api/v1/tickets","{\"subject\":\"Test\",\"category\":\"account\",\"message\":\"no trip\"}"));
        B2Cities.Sees(await c.Ok("ctl","GET","/api/v1/tickets?limit=100"),[open],[],"ctl tripless");
        B2Cities.Sees(await c.Ok("far","GET","/api/v1/tickets?limit=100"),[open],[],"far tripless");
        B2Cities.Sees(await c.Ok("nocity","GET","/api/v1/tickets?limit=100"),[],[open],"nocity tripless");
    }

    [PostgresFact]
    public async Task Staff_without_a_city_see_and_change_nothing_scoped()
    {
        await using var w=await BWorld.CreateAsync("b2nocity");
        var c=await B2Cities.CreateAsync(w);
        var incident=B2Cities.Id(await c.Ok("rider","POST","/api/v1/incidents","{\"tripId\":\""+c.Trip1+"\",\"category\":\"sos\",\"description\":\"test\"}"));
        var ticket=B2Cities.Id(await c.Ok("rider","POST","/api/v1/tickets","{\"subject\":\"Test\",\"category\":\"trip\",\"message\":\"test\",\"tripId\":\""+c.Trip1+"\"}"));
        var all=new[]{c.Trip1,c.Trip2,c.Rider1,c.Rider2,c.Captain1,c.Captain2,incident,ticket};
        foreach(var list in new[]{"trips","riders","captains","incidents","tickets"})
        {
            var (s,body)=await w.Send("nocity","GET",$"/api/v1/{list}?limit=100");
            Assert.True(s is 200 or 403,$"nocity {list}: {s} {body}");
            if(s==200)B2Cities.Sees(body,[],all,"nocity "+list);
        }
        var (ss,summary)=await w.Send("nocity","GET","/api/v1/incidents/summary");
        Assert.True(ss==403||ss==200&&Sos(summary)==0,$"nocity summary: {ss} {summary}");
        foreach(var path in new[]{$"trips/{c.Trip1}",$"riders/{c.Rider1}",$"captains/{c.Captain1}",$"incidents/{incident}",$"tickets/{ticket}"})
            await c.Refused("nocity","GET","/api/v1/"+path);
        var trip=await w.Trip();
        await c.Refused("nocity","POST",$"/api/v1/trips/{c.Trip1}/actions","{\"action\":\"cancel\",\"reasonCode\":\"changed\",\"cancellationQuoteId\":\""+Guid.NewGuid()+"\"}",trip.Version);
        await c.Refused("nocity","POST",$"/api/v1/riders/{c.Rider1}/account-actions","{\"action\":\"suspend\",\"reasonCode\":\"misconduct\",\"notes\":\"test\"}",1);
        Assert.Equal(trip.Version,(await w.Trip()).Version);
        Assert.Equal("active",(await w.Read(db=>db.Set<UserAccount>().AsNoTracking().SingleAsync(a=>a.Id==c.Rider1))).Status);
    }
}
