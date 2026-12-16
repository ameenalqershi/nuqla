using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.Api.Trips;

/// <summary>Explicit metering policy and coordinated tracking composition.
/// Map this instead of the isolated location endpoint, before lifecycle
/// qualification. Never enable from a default or inferred policy.</summary>
public static class TripMeteringRegistration
{
    public static IServiceCollection AddVerifiedTripMetering(this IServiceCollection services,MeteredTripPolicy policy)
    {
        policy.Validate();
        foreach(var required in new[]{typeof(IDispatchAcceptanceFence),typeof(IPickupLocationReadFence),
            typeof(ITrackingRepository),typeof(FleetDispatchService),typeof(TimeProvider)})
            if(services.Count(x=>x.ServiceType==required)!=1)throw new InvalidOperationException($"Exactly one {required.Name} required.");
        foreach(var owned in new[]{typeof(MeteredTripPolicy),typeof(TripMeteringAuthority),
            typeof(ITripCompletionAuthority),typeof(MeteredFleetLocationService),typeof(TripTransitionService)})
            if(services.Any(x=>x.ServiceType==owned))throw new InvalidOperationException($"Conflicting {owned.Name}.");
        if(services.Count(x=>x.ServiceType==typeof(TrackingService))>1||
            services.Count(x=>x.ServiceType==typeof(IFleetLocationTransaction))>1)
            throw new InvalidOperationException("Conflicting tracking services.");
        if(!services.Any(x=>x.ServiceType==typeof(TrackingService)))services.AddScoped<TrackingService>();
        if(!services.Any(x=>x.ServiceType==typeof(IFleetLocationTransaction)))
            services.AddScoped<IFleetLocationTransaction,PostgresFleetLocationTransaction>();
        services.AddSingleton(policy);
        services.AddScoped<TripMeteringAuthority>();
        services.AddScoped<ITripCompletionAuthority>(s=>s.GetRequiredService<TripMeteringAuthority>());
        services.AddScoped<MeteredFleetLocationService>();
        return services;
    }
    public static void MapVerifiedMeteredLocationUpdates(this IEndpointRouteBuilder app)
    {
        if(!app.ServiceProvider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(MeteredFleetLocationService)))
            throw new InvalidOperationException("Metering not configured.");
        app.MapPost("/api/v1/captains/me/location",async(HttpContext c,JsonElement body,
            MeteredFleetLocationService service,CancellationToken ct)=>
        {
            var actor=new AuthenticatedActor(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
                c.User.FindFirstValue(ClaimTypes.Role)!,[]);
            await service.UpdateAsync(actor,RequestContracts.Decode<LocationUpdate>(body),ct);
            return Results.NoContent();
        }).ForOperation("updateLocation").RequireRateLimiting("maps");
    }
}
