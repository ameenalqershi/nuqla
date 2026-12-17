using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Fleet;

namespace Nuqla.Api.Fleet;

public static class VerifiedCaptainDutyRegistration
{
    public static IServiceCollection AddVerifiedCaptainDuty(this IServiceCollection services)
    {
        foreach(var required in new[]{typeof(DocumentRequirements),typeof(IDispatchAcceptanceFence),
            typeof(IFleetEligibilitySource),typeof(IFleetDutyStore),typeof(IFleetCatalogStore)})
            if(services.Count(x=>x.ServiceType==required)!=1)
                throw new InvalidOperationException($"Exactly one {required.Name} required.");
        if(services.Any(x=>x.ServiceType==typeof(FleetDutyService)||x.ServiceType==typeof(VerifiedCaptainDutyService)))
            throw new InvalidOperationException("Conflicting captain duty composition.");
        services.AddScoped<FleetDutyService>();services.AddScoped<VerifiedCaptainDutyService>();
        return services;
    }
    public static void MapVerifiedCaptainDuty(this IEndpointRouteBuilder app)
    {
        if(!app.ServiceProvider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(VerifiedCaptainDutyService)))
            throw new InvalidOperationException("Verified duty composition required.");
        app.MapGet("/api/v1/captains/me",async(HttpContext c,VerifiedCaptainDutyService service,CancellationToken ct)=>
            Versioned(c,await service.ReadAsync(Actor(c),ct))).ForOperation("getCaptain");
        app.MapPut("/api/v1/captains/me/availability",async(HttpContext c,JsonElement body,
            VerifiedCaptainDutyService service,CancellationToken ct)=>
            Versioned(c,await service.SetAvailabilityAsync(Actor(c),RequestContracts.Decode<Availability>(body),c.Version(),ct)))
            .ForOperation("setAvailability");
        app.MapPut("/api/v1/captains/me/homeward-mode",async(HttpContext c,JsonElement body,VerifiedCaptainDutyService service,CancellationToken ct)=>
        {
            var request=RequestContracts.Decode<HomewardMode>(body);
            var captain=await service.SetHomewardAsync(Actor(c),request,c.Version(),ct);
            c.Response.Headers.CacheControl="no-store";c.Response.Headers.ETag=$"\"{captain.Version}\"";
            return Results.Ok(captain.Homeward??request with{Enabled=false});
        }).ForOperation("setHomewardMode");
    }
    private static IResult Versioned(HttpContext c,Captain value)
    {
        c.Response.Headers.CacheControl="no-store";c.Response.Headers.ETag=$"\"{value.Version}\"";
        return Results.Ok(value);
    }
    private static AuthenticatedActor Actor(HttpContext c)=>new(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!,[]);
}
