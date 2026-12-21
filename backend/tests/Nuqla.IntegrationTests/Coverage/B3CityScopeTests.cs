using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Fleet;
using Nuqla.Infrastructure.Geography;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>City scope for staff, round 3: vehicles, service zones, reports, and the resources that serve
/// every city by design (dispatch rules, vehicle categories). Reuses the two-city world of B2Cities.
/// Fixture people and vehicles are invented.</summary>
public sealed class B3CityScopeTests
{
    private static async Task<(Guid Category,Guid V1,Guid V2)> Vehicles(B2Cities c)
    {
        var category=new FleetCategory(Guid.NewGuid(),"Economy",4,true,null);
        var v1=new RegisteredVehicle(Guid.NewGuid(),c.Captain1,category,"Make","Model","TEST-001","White",4,2020);
        var v2=new RegisteredVehicle(Guid.NewGuid(),c.Captain2,category,"Make","Model","TEST-002","Blue",4,2021);
        await using var db=c.W.Db();
        db.AddRange(category,v1,v2);
        await db.SaveChangesAsync();
        return (category.Id,v1.Id,v2.Id);
    }

    private static int CategoryCount(string json,Guid category)
    {
        using var doc=JsonDocument.Parse(json);
        foreach(var row in doc.RootElement.GetProperty("categories").EnumerateArray())
            if(row.GetProperty("categoryId").GetGuid()==category)return row.GetProperty("vehicleCount").GetInt32();
        throw new Xunit.Sdk.XunitException($"no category {category} in {json}");
    }

    [PostgresFact]
    public async Task Vehicles_of_another_city_are_neither_counted_nor_decided()
    {
        await using var w=await BWorld.CreateAsync("b3vehicles");
        var c=await B2Cities.CreateAsync(w);
        var (category,v1,v2)=await Vehicles(c);
        // GET /api/v1/vehicles (listVehicles) is an explicit opt-in (FleetEndpoints.MapScopedFleetVehicleReader) that this
        // deployment does not map: no city's staff, not even the owner, can list vehicles, so none leak.
        foreach(var who in new[]{"ctl","owner"})await w.Expect(404,who,"GET","/api/v1/vehicles?limit=100");
        // Totals count only the staff member's city.
        Assert.Equal(1,CategoryCount(await c.Ok("ctl","GET","/api/v1/vehicles/summary"),category));
        Assert.Equal(1,CategoryCount(await c.Ok("far","GET","/api/v1/vehicles/summary"),category));
        Assert.Equal(2,CategoryCount(await c.Ok("owner","GET","/api/v1/vehicles/summary"),category));

        var before=await w.Read(db=>db.Set<RegisteredVehicle>().AsNoTracking().SingleAsync(v=>v.Id==v2));
        await c.Refused("ctl","POST",$"/api/v1/vehicles/{v2}/decision","{\"decision\":\"approve\"}",before.Version);
        await c.Refused("ctl","POST",$"/api/v1/vehicles/{v2}/decision","{\"decision\":\"reject\",\"reasonCode\":\"documents_invalid\",\"notes\":\"test\"}",before.Version);
        var after=await w.Read(db=>db.Set<RegisteredVehicle>().AsNoTracking().SingleAsync(v=>v.Id==v2));
        Assert.Equal((before.Version,before.Approval),(after.Version,after.Approval));
    }

    private static string ZoneBody(Guid city,string name)=>"{\"name\":\""+name+"\",\"polygon\":[{\"latitude\":14.2,\"longitude\":43.1},{\"latitude\":14.2,\"longitude\":43.4},"+
        "{\"latitude\":14.5,\"longitude\":43.4},{\"latitude\":14.5,\"longitude\":43.1}],\"enabled\":false,\"cityId\":\""+city+"\",\"priceMultiplierBasisPoints\":10000}";

    [PostgresFact]
    public async Task Service_zones_of_another_city_are_neither_listed_nor_changed_nor_moved()
    {
        await using var w=await BWorld.CreateAsync("b3zones");
        var c=await B2Cities.CreateAsync(w);
        B2Cities.Sees(await c.Ok("ctl","GET","/api/v1/zones?limit=100"),[w.Zone],[c.Zone2],"ctl zones");
        B2Cities.Sees(await c.Ok("far","GET","/api/v1/zones?limit=100"),[c.Zone2],[w.Zone],"far zones");
        B2Cities.Sees(await c.Ok("owner","GET","/api/v1/zones?limit=100"),[w.Zone,c.Zone2],[],"owner zones");
        await c.Refused("ctl","GET",$"/api/v1/zones?limit=100&cityId={w.Elsewhere}");

        var before=await w.Read(db=>new ZoneRepository(db).GetAsync(c.Zone2,default));
        // Neither edited in place, nor pulled into the staff member's own city.
        await c.Refused("ctl","PUT",$"/api/v1/zones/{c.Zone2}",ZoneBody(w.Elsewhere,"Changed"),1);
        await c.Refused("ctl","PUT",$"/api/v1/zones/{c.Zone2}",ZoneBody(w.City,"Moved"),1);
        // Nor is a new zone created in the other city.
        await c.Refused("ctl","POST","/api/v1/zones",ZoneBody(w.Elsewhere,"Created"));
        await c.Refused("ctl","POST","/api/v1/zones/approval-requests","{\"input\":"+ZoneBody(w.Elsewhere,"Proposed")+"}");
        await c.Refused("ctl","POST","/api/v1/zones/approval-requests","{\"zoneId\":\""+c.Zone2+"\",\"zoneVersion\":1,\"input\":"+ZoneBody(w.City,"Moved")+"}");
        var after=await w.Read(db=>new ZoneRepository(db).GetAsync(c.Zone2,default));
        Assert.Equal(JsonSerializer.Serialize(before),JsonSerializer.Serialize(after));
        Assert.Single(await w.Read(db=>new ZoneRepository(db).ListAsync(w.Elsewhere,null,100,default)));
        Assert.Equal(0,await w.Read(db=>db.Set<Nuqla.Domain.Authorization.ChangeProposal>().CountAsync()));
    }

    private static long TotalTrips(string json)
    {
        using var doc=JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("totalTrips").GetInt64();
    }

    [PostgresFact]
    public async Task Trip_report_totals_count_only_the_staff_members_city()
    {
        await using var w=await BWorld.CreateAsync("b3reports");
        var c=await B2Cities.CreateAsync(w);
        var from=DateTimeOffset.UtcNow.AddDays(-1).ToString("O");var to=DateTimeOffset.UtcNow.AddHours(1).ToString("O");
        var filter="{\"from\":\""+from+"\",\"to\":\""+to+"\"}";
        Assert.Equal(1,TotalTrips(await c.Ok("ctl","POST","/api/v1/reports/trips/summary",filter)));
        Assert.Equal(1,TotalTrips(await c.Ok("far","POST","/api/v1/reports/trips/summary",filter)));
        Assert.Equal(2,TotalTrips(await c.Ok("owner","POST","/api/v1/reports/trips/summary",filter)));
        Assert.Equal(1,TotalTrips(await c.Ok("owner","POST","/api/v1/reports/trips/summary","{\"from\":\""+from+"\",\"to\":\""+to+"\",\"cityId\":\""+w.Elsewhere+"\"}")));
        // Asking for the other city is refused, not answered with its numbers.
        var other="{\"from\":\""+from+"\",\"to\":\""+to+"\",\"cityId\":\""+w.Elsewhere+"\"}";
        foreach(var report in new[]{"trips","revenue","captains","riders","payments"})
            await c.Refused("ctl","POST",$"/api/v1/reports/{report}/summary",other);
    }

    [PostgresFact]
    public async Task Dispatch_rules_serve_every_city_and_only_all_city_staff_change_them()
    {
        await using var w=await BWorld.CreateAsync("b3dispatch");
        var c=await B2Cities.CreateAsync(w);
        // DispatchRuleService: "The rules serve every city, so only staff who work for all cities may change them."
        var listed=await c.Ok("ctl","GET","/api/v1/dispatch-rules?limit=100");
        Assert.Equal(listed,await c.Ok("far","GET","/api/v1/dispatch-rules?limit=100"));
        using var doc=JsonDocument.Parse(listed);
        var rule=doc.RootElement.GetProperty("items")[0];
        var id=rule.GetProperty("id").GetGuid();var version=rule.GetProperty("version").GetInt64();
        string Body(int radius)=>"{\"radiusMeters\":"+radius+",\"offerTimeoutSeconds\":"+rule.GetProperty("offerTimeoutSeconds").GetInt32()+
            ",\"maxAttempts\":"+rule.GetProperty("maxAttempts").GetInt32()+",\"etaWeightBasisPoints\":"+rule.GetProperty("etaWeightBasisPoints").GetInt32()+
            ",\"distanceWeightBasisPoints\":"+rule.GetProperty("distanceWeightBasisPoints").GetInt32()+",\"ratingWeightBasisPoints\":"+rule.GetProperty("ratingWeightBasisPoints").GetInt32()+
            ",\"fairnessWeightBasisPoints\":"+rule.GetProperty("fairnessWeightBasisPoints").GetInt32()+"}";
        var radius=rule.GetProperty("radiusMeters").GetInt32();
        var next=radius==5000?6000:5000;
        foreach(var who in new[]{"ctl","far","nocity"})
            await w.Expect(403,who,"PUT",$"/api/v1/dispatch-rules/{id}",Body(next),version,"forbidden");
        Assert.Equal(0,await w.Read(db=>db.Set<DispatchRuleSet>().CountAsync()));
        Assert.Equal(listed,await c.Ok("ctl","GET","/api/v1/dispatch-rules?limit=100"));
        // The owner works for all cities: the change lands once and every city sees it.
        await c.Ok("owner","PUT",$"/api/v1/dispatch-rules/{id}",Body(next),version);
        var stored=await w.Read(db=>db.Set<DispatchRuleSet>().AsNoTracking().SingleAsync());
        Assert.Equal((next,version+1),(stored.Values.RadiusMeters,stored.Version));
        Assert.Contains($"\"radiusMeters\":{next}",await c.Ok("far","GET","/api/v1/dispatch-rules?limit=100"));
        await w.Expect(412,"owner","PUT",$"/api/v1/dispatch-rules/{id}",Body(radius),version);
        Assert.Equal(version+1,(await w.Read(db=>db.Set<DispatchRuleSet>().AsNoTracking().SingleAsync())).Version);
    }

    [PostgresFact]
    public async Task Vehicle_categories_serve_every_city_by_design()
    {
        await using var w=await BWorld.CreateAsync("b3categories");
        var c=await B2Cities.CreateAsync(w);
        var (category,_,_)=await Vehicles(c);
        // StaffScope "category": categories serve every city; the two-person rule limits who may decide.
        B2Cities.Sees(await c.Ok("ctl","GET","/api/v1/vehicle-categories?limit=100"),[category],[],"ctl categories");
        B2Cities.Sees(await c.Ok("far","GET","/api/v1/vehicle-categories?limit=100"),[category],[],"far categories");
        B2Cities.Sees(await c.Ok("owner","GET","/api/v1/vehicle-categories?limit=100"),[category],[],"owner categories");
    }
}
