using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Identity;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Captains, their documents and their vehicles through the real host: the captain's own
/// routes refuse other roles and malformed requests, and staff routes refuse staff without the
/// permission or of another city, leaving the captain's account as it was.</summary>
public sealed class BFleetCoverageTests
{
    [PostgresFact]
    public async Task Captain_own_routes_refuse_other_roles_and_malformed_requests()
    {
        await using var w=await BWorld.CreateAsync("fleetown");
        var upload=$"/api/v1/captains/me/documents/uploads/{Guid.NewGuid()}";
        await w.Expect(403,"rider","POST",upload+"/complete",code:"forbidden");
        await w.Expect(404,"captain","POST",upload+"/complete",code:"not_found");
        await w.Expect(403,"rider","GET",upload,code:"forbidden");
        await w.Expect(404,"captain","GET",upload,code:"not_found");
        await w.Expect(403,"rider","GET","/api/v1/captains/me/documents",code:"forbidden");
        await w.Expect(403,"ctl","GET","/api/v1/captains/me/documents",code:"forbidden");
        var (status,body)=await w.Send("captain","GET","/api/v1/captains/me/documents");
        Assert.Equal(200,status);Assert.Equal("{\"items\":[]}",body);

        await w.Expect(400,"captain","POST","/api/v1/captains/me/documents/upload","{}",code:"validation_failed");
        await w.Expect(403,"rider","POST","/api/v1/captains/me/documents","{}",code:"forbidden");
        await w.Expect(400,"captain","POST","/api/v1/captains/me/documents","{}",code:"validation_failed");
        await w.Expect(403,"rider","POST","/api/v1/captains/me/identity","{}",code:"forbidden");
        await w.Expect(400,"captain","POST","/api/v1/captains/me/identity","{}",code:"validation_failed");
        await w.Expect(400,"captain","POST","/api/v1/captains/me/registration","{}",code:"validation_failed");
        await w.Expect(403,"rider","PUT","/api/v1/captains/me/availability","{\"online\":true}",code:"forbidden");
        await w.Expect(400,"captain","PUT","/api/v1/captains/me/availability","{}",code:"validation_failed");
        await w.Expect(400,"captain","PUT","/api/v1/captains/me/availability","{\"online\":\"yes\"}",code:"validation_failed");
        await w.Expect(400,"captain","PUT","/api/v1/captains/me/homeward-mode","{}",code:"validation_failed");
        await w.Expect(400,"captain","POST","/api/v1/captains/me/location","{}",code:"validation_failed");
        await w.Expect(400,"captain","PUT","/api/v1/captains/me/vehicle","{}",code:"validation_failed");

        // Nothing was registered or submitted by the refused requests.
        (status,body)=await w.Send("captain","GET","/api/v1/captains/me/documents");
        Assert.Equal((200,"{\"items\":[]}"),(status,body));
    }

    [PostgresFact]
    public async Task Staff_captain_routes_refuse_staff_without_permission_or_of_another_city()
    {
        await using var w=await BWorld.CreateAsync("fleetstaff");
        var captain=w.People["captain"].Id;
        var path=$"/api/v1/captains/{captain}";
        foreach(var who in new[]{"ctl0","far","captain","rider"})
        {
            await w.Expect(403,who,"GET",path,code:"forbidden");
            await w.Expect(403,who,"GET",path+"/documents",code:"forbidden");
        }
        await w.Expect(403,"ctl0","POST",path+"/decision","{\"decision\":\"approve\"}",1,"forbidden");
        await w.Expect(403,"captain","POST",path+"/decision","{\"decision\":\"approve\"}",1,"forbidden");
        await w.Expect(400,"ctl","POST",path+"/decision","{}",1,"validation_failed");
        await w.Expect(400,"ctl","POST",path+"/decision","{\"decision\":\"maybe\"}",1,"validation_failed");
        await w.Expect(400,"ctl","POST",$"/api/v1/vehicles/{Guid.NewGuid()}/decision","{}",1,"validation_failed");
        await w.Expect(400,"ctl","POST",$"/api/v1/vehicles/{Guid.NewGuid()}/decision","{\"decision\":\"maybe\"}",1,"validation_failed");
        await w.Expect(400,"ctl","POST",path+"/account-actions","{}",1,"validation_failed");
        await w.Expect(400,"ctl","POST",path+"/account-actions","{\"action\":\"explode\",\"reasonCode\":\"misconduct\"}",1,"validation_failed");

        // The cities: every signed-in role may list them, staff only with the permission.
        await w.Expect(403,"ctl0","GET","/api/v1/cities",code:"forbidden");
        var (status,body)=await w.Send("rider","GET","/api/v1/cities");
        Assert.Equal(200,status);Assert.Contains(w.City.ToString(),body);Assert.Contains(w.Elsewhere.ToString(),body);

        var account=await w.Read(db=>db.Set<UserAccount>().AsNoTracking().SingleAsync(a=>a.Id==captain));
        Assert.Equal("active",account.Status);
        Assert.Equal(w.People["captain"].Version,account.Version);
    }

    // Staff resources scoped by city answer 403 for an id that does not exist, even to the owner who holds every
    // permission: a staff member learns nothing of records outside their reach, and a missing id looks the same.
    [PostgresFact]
    public async Task Unknown_ids_reveal_nothing_to_staff()
    {
        await using var w=await BWorld.CreateAsync("fleetmissing");
        var id=Guid.NewGuid();
        await w.Expect(403,"owner","GET",$"/api/v1/captains/{id}",code:"forbidden");
        await w.Expect(403,"owner","GET",$"/api/v1/captains/{id}/documents",code:"forbidden");
        await w.Expect(403,"owner","POST",$"/api/v1/captains/{id}/decision","{\"decision\":\"approve\"}",1,"forbidden");
        await w.Expect(403,"owner","POST",$"/api/v1/vehicles/{id}/decision","{\"decision\":\"approve\"}",1,"forbidden");
        await w.Expect(403,"owner","POST",$"/api/v1/captains/{id}/account-actions","{\"action\":\"suspend\",\"reasonCode\":\"misconduct\"}",1,"forbidden");
        await w.Expect(403,"owner","GET",$"/api/v1/trips/{id}/events",code:"forbidden");
        await w.Expect(403,"owner","GET",$"/api/v1/trips/{id}/candidates",code:"forbidden");
        await w.Expect(403,"owner","POST",$"/api/v1/trips/{id}/reassign","{\"captainId\":\""+w.People["captain"].Id+"\",\"reasonCode\":\"captain_unavailable\"}",1,"forbidden");
        const string price="{\"baseFare\":{\"minorUnits\":1000,\"currency\":\"YER\"},\"perKm\":{\"minorUnits\":100,\"currency\":\"YER\"},\"perMinute\":{\"minorUnits\":10,\"currency\":\"YER\"},\"minimumFare\":{\"minorUnits\":1000,\"currency\":\"YER\"},\"waitingPerMinute\":{\"minorUnits\":10,\"currency\":\"YER\"},\"peakMultiplierBasisPoints\":10000,\"commissionBasisPoints\":1000,\"effectiveFrom\":\"2027-01-01T00:00:00Z\",\"enabled\":true}";
        await w.Expect(403,"owner","PUT",$"/api/v1/pricing-rules/{id}",price,1,"forbidden");
        await w.Expect(403,"owner","POST",$"/api/v1/pricing-rules/{id}/approval-requests",price,1,"forbidden");
    }
}
