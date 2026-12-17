using System.Security.Claims;
using Nuqla.Api.Http;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.Api.Trips;

/// <summary>Explicit opt-in lifecycle. A production completion source is
/// not guessed. A registered authority is required to enable completion;
/// no permissive default or user-submitted metering is installed.</summary>
public static class TripLifecycleRegistration
{
    public static IServiceCollection AddVerifiedTripLifecycle(this IServiceCollection services,
        VerifiedTripArrivalPolicy arrivalPolicy,byte[] startSecret,TimeSpan startLifetime,int attemptLimit,
        TimeSpan completionPresenceLimit)
    {
        arrivalPolicy.Validate();
        ArgumentNullException.ThrowIfNull(startSecret);
        if(startSecret.Length<32||startLifetime<TimeSpan.FromMinutes(1)||startLifetime>TimeSpan.FromMinutes(15)||
            attemptLimit is <1 or >10||completionPresenceLimit<=TimeSpan.Zero||completionPresenceLimit>TimeSpan.FromHours(1))
            throw new ArgumentException("Explicit trip lifecycle policies and start secret required.");
        foreach(var required in new[]{typeof(IDispatchAcceptanceFence),typeof(IPickupLocationReadFence),
            typeof(IZoneCatalogReadFence),typeof(IZoneRepository),typeof(LocationAcceptancePolicy),
            typeof(IFleetEligibilitySource),typeof(TimeProvider),typeof(TripCancellationService)})
            if(services.Count(x=>x.ServiceType==required)!=1)throw new InvalidOperationException($"Exactly one {required.Name} required.");
        foreach(var owned in new[]{typeof(VerifiedTripArrivalPolicy),typeof(TripStartCodePolicy),typeof(ITripArrivalAuthority),
            typeof(TripStartService),typeof(TripTransitionService),typeof(TripCompletionService)})
            if(services.Any(x=>x.ServiceType==owned))throw new InvalidOperationException($"Conflicting {owned.Name}.");
        if(services.Count(x=>x.ServiceType==typeof(ITripCompletionAuthority))>1)
            throw new InvalidOperationException("Conflicting completion authority.");
        var stableSecret=startSecret.ToArray();
        services.AddSingleton(arrivalPolicy);
        services.AddSingleton(new TripStartCodePolicy(startLifetime));
        services.AddScoped<ITripArrivalAuthority,VerifiedTripArrivalAuthority>();
        services.AddScoped(s=>new TripStartService(s.GetRequiredService<NuqlaDbContext>(),
            s.GetRequiredService<TimeProvider>(),stableSecret,s.GetRequiredService<TripStartCodePolicy>().Lifetime,attemptLimit));
        if(services.Any(x=>x.ServiceType==typeof(ITripCompletionAuthority)))
            services.AddScoped(s=>new TripCompletionService(s.GetRequiredService<NuqlaDbContext>(),
                s.GetRequiredService<TimeProvider>(),s.GetRequiredService<ITripCompletionAuthority>(),
                s.GetRequiredService<IFleetEligibilitySource>(),completionPresenceLimit));
        services.AddScoped(s=>new TripTransitionService(s.GetRequiredService<NuqlaDbContext>(),
            s.GetRequiredService<TimeProvider>(),s.GetRequiredService<IDispatchAcceptanceFence>(),
            s.GetRequiredService<ITripArrivalAuthority>(),s.GetRequiredService<TripStartService>(),
            s.GetService<TripCompletionService>(),s.GetService<TripMeteringAuthority>(),s.GetService<TripNoShowService>()));
        return services;
    }

    public static void MapVerifiedTripStartCode(this IEndpointRouteBuilder app)
    {
        if(!app.ServiceProvider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(TripStartService)))
            throw new InvalidOperationException("Verified trip lifecycle composition required.");
        app.MapGet("/api/v1/trips/{id:guid}/start-code",async(Guid id,HttpContext c,TripStartService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            var actor=new AuthenticatedActor(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
                c.User.FindFirstValue(ClaimTypes.Role)!,[]);
            var code=await service.IssueAsync(actor,id,ct);
            return Results.Ok(new TripStartCode(code.Code,code.ExpiresAt));
        }).ForOperation("getTripStartCode").RequireRateLimiting("authentication");
    }
}
