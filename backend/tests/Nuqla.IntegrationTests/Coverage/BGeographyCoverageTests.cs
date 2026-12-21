using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nuqla.Api.Composition;
using Nuqla.Api.Fleet;
using Nuqla.Api.Geography;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.IntegrationTests.Geography;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Zones, dispatch and pricing rules, fare quotes and place lookups through the real host.</summary>
public sealed class BGeographyCoverageTests
{
    private const string Dispatch="{\"radiusMeters\":3000,\"offerTimeoutSeconds\":30,\"maxAttempts\":3,\"etaWeightBasisPoints\":2500,\"distanceWeightBasisPoints\":2500,\"ratingWeightBasisPoints\":2500,\"fairnessWeightBasisPoints\":2500}";

    private static string ZoneBody(Guid city,int multiplier=10000,string name="Zone B")=>
        "{\"name\":\""+name+"\",\"polygon\":[{\"latitude\":15.2,\"longitude\":44.1},{\"latitude\":15.2,\"longitude\":44.4},{\"latitude\":15.5,\"longitude\":44.4}],\"enabled\":true,\"cityId\":\""+city+"\",\"priceMultiplierBasisPoints\":"+multiplier+"}";

    /// <summary>Stands in for the external map provider only.</summary>
    private sealed class Places:ILocationProvider
    {
        public static readonly Address Found=new(Guid.Parse("6b1f0a52-3c0e-4d55-9d8e-2f6a1b7c9e01"),"Test square","Test square, test city",new(15.35,44.2));
        public Task<AddressPage> SearchAsync(PlaceQuery query,string? cursor,int limit,CancellationToken ct)=>Task.FromResult(new AddressPage([Found]));
        public Task<Address?> ReverseAsync(GeoPoint point,CancellationToken ct)=>Task.FromResult<Address?>(Found with{Point=point});
    }

    [PostgresFact]
    public async Task Zone_dispatch_and_pricing_changes_refuse_and_leave_the_zone_unchanged()
    {
        await using var w=await BWorld.CreateAsync("zones");
        var zone=$"/api/v1/zones/{w.Zone}";
        async Task<ServiceZone> Zone()=>(await w.Read(db=>new ZoneRepository(db).GetAsync(w.Zone,default)))!;
        var before=await Zone();

        await w.Expect(400,"ctl","POST","/api/v1/zones","{}",code:"validation_failed");
        await w.Expect(400,"ctl","POST","/api/v1/zones",ZoneBody(w.City,name:new string('z',500)),code:"validation_failed");
        await w.Expect(400,"ctl","POST","/api/v1/zones/approval-requests","{}",code:"validation_failed");
        await w.Expect(403,"ctl0","PUT",zone,ZoneBody(w.City),before.Version,"forbidden");
        await w.Expect(403,"captain","PUT",zone,ZoneBody(w.City),before.Version,"forbidden");
        // Staff of another city may not change a zone of this city.
        await w.Expect(403,"far","PUT",zone,ZoneBody(w.City),before.Version,"forbidden");
        await w.Expect(400,"ctl","PUT",zone,"{}",before.Version,"validation_failed");
        await w.Expect(400,"ctl","PUT",zone,ZoneBody(w.City,-1),before.Version,"validation_failed");
        await w.Expect(404,"ctl","PUT",$"/api/v1/zones/{Guid.NewGuid()}",ZoneBody(w.City),1,"not_found");
        var after=await Zone();
        Assert.Equal((before.Name,before.Version,before.PriceMultiplierBasisPoints,before.Enabled),(after.Name,after.Version,after.PriceMultiplierBasisPoints,after.Enabled));
        Assert.Single(await w.Read(db=>new ZoneRepository(db).ListAsync(null,null,10,default)));

        var rule=$"/api/v1/dispatch-rules/{Guid.NewGuid()}";
        await w.Expect(403,"ctl0","PUT",rule,Dispatch,1,"forbidden");
        await w.Expect(403,"captain","PUT",rule,Dispatch,1,"forbidden");
        await w.Expect(400,"ctl","PUT",rule,"{}",1,"validation_failed");
        await w.Expect(404,"ctl","PUT",rule,Dispatch,1,"not_found");

        await w.Expect(400,"ctl","PUT",$"/api/v1/pricing-rules/{Guid.NewGuid()}","{}",1,"validation_failed");
        await w.Expect(400,"ctl","POST",$"/api/v1/pricing-rules/{Guid.NewGuid()}/approval-requests","{}",1,"validation_failed");
        await w.Expect(400,"rider","POST","/api/v1/fare-quotes","{}",code:"validation_failed");
        await w.Expect(400,"rider","POST","/api/v1/fare-quotes/options","{}",code:"validation_failed");
    }

    [PostgresFact]
    public async Task Place_search_and_reverse_lookup_are_for_riders_and_captains()
    {
        await using var w=await BWorld.CreateAsync("places",s=>{s.RemoveAll<ILocationProvider>();s.AddSingleton<ILocationProvider,Places>();});
        foreach(var (path,ok) in new[]{("/api/v1/locations/search","{\"query\":\"Test square\"}"),("/api/v1/locations/reverse","{\"latitude\":15.35,\"longitude\":44.2}")})
        {
            await w.Expect(403,"ctl","POST",path,ok,code:"forbidden");
            await w.Expect(400,"rider","POST",path,"{}",code:"validation_failed");
            await w.Expect(400,"rider","POST",path,"\"x\"",code:"validation_failed");
            foreach(var who in new[]{"rider","captain"})
            {
                var (status,body)=await w.Send(who,"POST",path,ok);
                Assert.True(status==200,$"{who} {path}: {status} {body}");
                Assert.Contains("Test square, test city",body);
            }
        }
        await w.Expect(400,"rider","POST","/api/v1/locations/search","{\"query\":\"x\"}",code:"validation_failed");
        await w.Expect(400,"rider","POST","/api/v1/locations/reverse","{\"latitude\":95,\"longitude\":44.2}",code:"validation_failed");
    }
}
