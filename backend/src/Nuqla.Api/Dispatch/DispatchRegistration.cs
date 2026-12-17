using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Dispatch;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.Api.Dispatch;

/// <summary>Explicit qualification composition. Does not start a hosted
/// scheduler or advertise production routes by default.</summary>
public static class DispatchRegistration
{
    public static IServiceCollection AddVerifiedDispatch(this IServiceCollection services,DispatchBatchPolicy policy)
    {
        policy.Validate();
        foreach(var required in new[]{typeof(FleetDispatchService),typeof(IFleetEligibilitySource),
            typeof(IFleetGeography),typeof(IPickupLocationCommitGuard),typeof(TimeProvider)})
            if(services.Count(x=>x.ServiceType==required)!=1)throw new InvalidOperationException($"Exactly one {required.Name} required.");
        foreach(var owned in new[]{typeof(DispatchBatchPolicy),typeof(IDispatchOfferStore),typeof(IDispatchCommandSession),
            typeof(ITripDispatchParticipant),typeof(DispatchAcceptanceParticipant),typeof(DispatchRejectionParticipant),
            typeof(DispatchOfferIssuanceParticipant),typeof(DispatchSweepService),typeof(DispatchOfferCommands)})
            if(services.Any(x=>x.ServiceType==owned))throw new InvalidOperationException($"Conflicting {owned.Name}.");
        if(services.Count(x=>x.ServiceType==typeof(IDispatchAcceptanceFence))>1)
            throw new InvalidOperationException("Conflicting dispatch fence.");
        if(!services.Any(x=>x.ServiceType==typeof(IDispatchAcceptanceFence)))
            services.AddScoped<IDispatchAcceptanceFence,PostgresDispatchAcceptanceFence>();
        services.AddSingleton(policy);
        services.AddScoped<IDispatchOfferStore>(s=>new EfDispatchOfferStore(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<IDispatchCommandSession,EfDispatchCommandSession>();
        services.AddScoped<ITripDispatchParticipant,TripDispatchParticipant>();
        services.AddScoped<DispatchAcceptanceParticipant>();
        services.AddScoped<DispatchRejectionParticipant>();
        services.AddScoped<DispatchOfferIssuanceParticipant>();
        services.AddScoped<DispatchRuleService>();
        services.AddScoped<DispatchSweepService>();
        services.AddScoped<DispatchOfferCommands>();
        return services;
    }

    public static void MapVerifiedDispatch(this IEndpointRouteBuilder app)
    {
        if(!app.ServiceProvider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(DispatchOfferCommands)))
            throw new InvalidOperationException("Verified dispatch composition required.");
        app.MapGet("/api/v1/offers",async(HttpContext c,DispatchOfferCommands service,string? cursor,int? limit,CancellationToken ct)=>
            Results.Ok(await service.ListAsync(Actor(c),cursor,limit??25,ct))).ForOperation("listOffers");
        app.MapPost("/api/v1/offers/{id:guid}/accept",async(Guid id,HttpContext c,DispatchOfferCommands service,CancellationToken ct)=>
        {
            var trip=await service.AcceptAsync(Actor(c),id,c.Version(),c.Request.Headers["Idempotency-Key"].ToString(),ct);
            c.Response.Headers.ETag=$"\"{trip.Version}\"";
            return Results.Ok(trip);
        }).ForOperation("acceptOffer").RequireRateLimiting("maps");
        app.MapPost("/api/v1/offers/{id:guid}/reject",async(Guid id,HttpContext c,JsonElement body,DispatchOfferCommands service,CancellationToken ct)=>
        {
            await service.RejectAsync(Actor(c),id,c.Version(),c.Request.Headers["Idempotency-Key"].ToString(),
                RequestContracts.Decode<Reason>(body),ct);
            return Results.NoContent();
        }).ForOperation("rejectOffer");
    }
    public static void MapDispatchRules(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/dispatch-rules",async(HttpContext c,DispatchRuleService service,string? cursor,int? limit,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.ListAsync(Nuqla.Api.CaptainOnboarding.CaptainDocumentRegistration.Actor(c),cursor,limit??25,ct));
        }).ForOperation("listDispatchRules");
        app.MapPut("/api/v1/dispatch-rules/{id:guid}",async(Guid id,HttpContext c,JsonElement body,DispatchRuleService service,CancellationToken ct)=>
        {
            var rule=await service.UpdateAsync(Nuqla.Api.CaptainOnboarding.CaptainDocumentRegistration.Actor(c),id,
                RequestContracts.Decode<DispatchRuleInput>(body),c.Version(),ct);
            c.Response.Headers.ETag=$"\"{rule.Version}\"";
            return Results.Ok(rule);
        }).ForOperation("updateDispatch");
    }
    private static AuthenticatedActor Actor(HttpContext c)=>new(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!,[]);
}
