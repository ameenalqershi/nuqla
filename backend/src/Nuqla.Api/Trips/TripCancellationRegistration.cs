using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Dispatch;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.Api.Trips;

/// <summary>Explicit qualification candidate. The shared transition route is
/// not enabled in default Program until its other actions are qualified.</summary>
public static class TripCancellationRegistration
{
    public static IServiceCollection AddPreStartCancellation(this IServiceCollection services,PreStartCancellationPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if(services.Count(s=>s.ServiceType==typeof(FleetDispatchService))!=1 ||
            services.Any(s=>s.ServiceType==typeof(PreStartCancellationPolicy)||s.ServiceType==typeof(TripCancellationService)) ||
            services.Count(s=>s.ServiceType==typeof(IDispatchAcceptanceFence))>1)
            throw new InvalidOperationException("Explicit fleet and cancellation composition required.");
        if(!services.Any(s=>s.ServiceType==typeof(IDispatchAcceptanceFence)))
            services.AddScoped<IDispatchAcceptanceFence,PostgresDispatchAcceptanceFence>();
        services.AddSingleton(policy);
        services.AddScoped<TripCancellationService>();
        return services;
    }
    public static void MapPreStartCancellation(this IEndpointRouteBuilder app)
    {
        if(!app.ServiceProvider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(TripCancellationService)))
            throw new InvalidOperationException("Cancellation policy not configured.");
        app.MapPost("/api/v1/trips/{id:guid}/cancellation-quote",async(Guid id,HttpContext c,JsonElement body,
            TripCancellationService service,CancellationToken ct)=>
            Results.Ok(await service.QuoteAsync(Actor(c),id,RequestContracts.Decode<CancellationRequest>(body),ct)))
            .ForOperation("quoteCancellation");
        app.MapPost("/api/v1/trips/{id:guid}/actions",async(Guid id,HttpContext c,JsonElement body,
            TripCancellationService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            var request=RequestContracts.Decode<TripAction>(body);
            var actor=Actor(c);
            var version=c.Version();
            var key=c.Request.Headers["Idempotency-Key"].ToString();
            var trip=request.Action=="cancel"
                ? await service.CancelAsync(actor,id,version,key,request,ct)
                : await (c.RequestServices.GetService<TripTransitionService>()
                    ?? throw new Nuqla.Application.Common.AppFault(409,"state_conflict","سياسة انتقال الرحلة غير متاحة"))
                    .ExecuteAsync(actor,id,version,key,request,ct);
            c.Response.Headers.ETag=$"\"{trip.Version}\"";
            return Results.Ok(trip);
        }).ForOperation("transitionTrip");
    }
    private static AuthenticatedActor Actor(HttpContext c)=>new(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(p=>p.Value).ToArray());
}
