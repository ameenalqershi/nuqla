using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Pricing;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Pricing;

namespace Nuqla.Api.Pricing;

/// <summary>Explicit opt-in composition. Actual fleet, geography and policy ports
/// must be registered by their owners; no fallback provider and no Program change.</summary>
public static class PricingFareRegistration
{
    public static IServiceCollection AddVerifiedFareRequests(this IServiceCollection services, FareRequestLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();
        if (services.Any(d => d.ServiceType == typeof(FareRequestLimits) ||
            d.ServiceType == typeof(IPricingFleetCommitGuard) || d.ServiceType == typeof(IPricingZoneCommitGuard)))
            throw new InvalidOperationException("Verified fare composition already configured.");
        services.AddSingleton(limits);
        services.AddScoped<IPricingFleetCommitGuard, PricingFleetCommitGuard>();
        services.AddScoped<IPricingZoneCommitGuard, PricingZoneCommitGuard>();
        services.AddScoped<CoordinatedFareContextResolver>();
        services.AddScoped<FareQuoteCommand>();
        services.AddScoped<FareOptionsService>();
        services.AddScoped<CoordinatedFareRequests>();
        return services;
    }

    public static void MapVerifiedFareRequests(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/fare-quotes", async (HttpContext context, JsonElement body,
            CoordinatedFareRequests service, CancellationToken ct) =>
            Results.Ok(await service.QuoteAsync(PricingEndpoints.Actor(context),
                context.Request.Headers["Idempotency-Key"].ToString(),
                RequestContracts.Decode<FareRequest>(body), ct))).ForOperation("quoteFare");
        app.MapPost("/api/v1/fare-quotes/options", async (HttpContext context, JsonElement body,
            CoordinatedFareRequests service, CancellationToken ct) =>
            Results.Ok(await service.OptionsAsync(PricingEndpoints.Actor(context),
                RequestContracts.Decode<FareRequest>(body), ct))).ForOperation("quoteFareOptions");
    }
}
