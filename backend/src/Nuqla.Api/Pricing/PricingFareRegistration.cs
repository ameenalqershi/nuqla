using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Common;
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
            d.ServiceType == typeof(IPricingFleetCommitGuard) || d.ServiceType == typeof(IPricingZoneCommitGuard) ||
            d.ServiceType == typeof(IFareCandidateDiscovery) || d.ServiceType == typeof(CoordinatedFareContextResolver) || d.ServiceType == typeof(FareQuoteCommand) ||
            d.ServiceType == typeof(FareOptionsService) || d.ServiceType == typeof(CoordinatedFareRequests)))
            throw new InvalidOperationException("Verified fare composition already configured.");
        // Validate explicit owner-supplied dependencies before adding handlers.
        // Missing/ambiguous authorities must not produce a partially active host.
        foreach (var required in new[] { typeof(IFareRequestPolicyAuthority),
            typeof(IFareGeography), typeof(IFleetGeography), typeof(IFleetCatalogStore),
            typeof(FleetDispatchService), typeof(IZoneEvidenceGuard),
            typeof(IPricingRepository), typeof(PricingService), typeof(IIdempotentCommand), typeof(IUnitOfWork) })
            if (services.Count(d => d.ServiceType == required) != 1)
                throw new InvalidOperationException($"Exactly one {required.Name} registration is required.");
        services.AddSingleton(limits);
        services.AddScoped<IPricingFleetCommitGuard, PricingFleetCommitGuard>();
        services.AddScoped<IPricingZoneCommitGuard, PricingZoneCommitGuard>();
        services.AddScoped<IFareCandidateDiscovery, ScopedFareCandidateDiscovery>();
        services.AddScoped<CoordinatedFareContextResolver>();
        services.AddScoped<FareQuoteCommand>();
        services.AddScoped<FareOptionsService>();
        services.AddScoped<CoordinatedFareRequests>();
        return services;
    }

    private sealed record FareOperation(string Id);

    // The shared composition owner explicitly chooses each qualified operation.
    // Validate the entire selection before mapping anything.
    public static void MapVerifiedFareRequests(this IEndpointRouteBuilder app, params string[] operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        var selected = operations.ToArray();
        if (selected.Distinct(StringComparer.Ordinal).Count() != selected.Length ||
            selected.Any(op => op is not ("quoteFare" or "quoteFareOptions")))
            throw new ArgumentException("Unknown or duplicate fare operation.", nameof(operations));
        if (selected.Length == 0) return;
        var services = app.ServiceProvider.GetRequiredService<IServiceProviderIsService>();
        if (!services.IsService(typeof(CoordinatedFareRequests)))
            throw new InvalidOperationException("Verified fare composition is required.");
        var existing = app.DataSources.SelectMany(x => x.Endpoints)
            .Select(e => e.Metadata.GetMetadata<FareOperation>()?.Id)
            .Where(id => id is not null).ToHashSet(StringComparer.Ordinal);
        if (selected.Any(existing.Contains))
            throw new InvalidOperationException("Fare operation already mapped.");
        foreach (var operation in selected)
        {
            if (operation == "quoteFare") MapQuote(app);
            else MapOptions(app);
        }
    }

    private static void MapQuote(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/fare-quotes", async (HttpContext context, JsonElement body,
            CoordinatedFareRequests service, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.QuoteAsync(PricingEndpoints.Actor(context),
                context.Request.Headers["Idempotency-Key"].ToString(),
                RequestContracts.Decode<FareRequest>(body), ct));
        }).ForOperation("quoteFare").RequireRateLimiting("maps").WithMetadata(new FareOperation("quoteFare"));
    }

    private static void MapOptions(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/fare-quotes/options", async (HttpContext context, JsonElement body,
            CoordinatedFareRequests service, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.OptionsAsync(PricingEndpoints.Actor(context),
                RequestContracts.Decode<FareRequest>(body), ct));
        }).ForOperation("quoteFareOptions").RequireRateLimiting("maps").WithMetadata(new FareOperation("quoteFareOptions"));
    }
}
