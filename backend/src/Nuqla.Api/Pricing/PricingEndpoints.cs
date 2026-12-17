using System.Security.Claims;
using System.Text.Json;
using Nuqla.Contracts.V1;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Infrastructure.Pricing;

namespace Nuqla.Api.Pricing;

public static class PricingEndpoints
{
    public static void MapPricing(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/pricing-rules", async (HttpContext context, PricingService service,
            string? cursor, int? limit, CancellationToken ct) =>
        {
            var page = await service.ListAsync(Actor(context), cursor, limit ?? 25, ct);
            // Hosts without price editing have no approval service and no pending changes.
            return Results.Ok(context.RequestServices.GetService<PricingApprovalService>() is { } approvals
                ? await approvals.DescribeAsync(Actor(context), page, ct) : page);
        })
            .ForOperation("listPricing");
    }

    /// <summary>Price and commission editing with two-person approval.</summary>
    public static IServiceCollection AddPricingApproval(this IServiceCollection services)
    {
        services.AddScoped<PricingApprovalService>();
        services.AddScoped<IPricingAdministrationAuthority>(sp => sp.GetRequiredService<PricingApprovalService>());
        services.AddScoped<ScopedPricingAdministration>();
        return services;
    }

    public static void MapPricingApproval(this IEndpointRouteBuilder app)
    {
        app.MapScopedPricingAdministration();
        app.MapPost("/api/v1/pricing-rules/{id:guid}/approval-requests", async (Guid id, JsonElement body,
            HttpContext context, PricingApprovalService service, CancellationToken ct) =>
            Results.Ok(await service.RequestAsync(Actor(context), id, RequestContracts.Decode<PricingRuleInput>(body),
                context.Version(), context.Request.Headers["Idempotency-Key"].ToString(), ct)))
            .ForOperation("requestPricingApproval");
    }

    // Requires a real scoped independent approval and audit authority.
    public static void MapScopedPricingAdministration(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/pricing-rules/{id:guid}", async (Guid id, JsonElement body,
            HttpContext context, ScopedPricingAdministration service, CancellationToken ct) =>
        {
            var rule = await service.UpdateAsync(Actor(context), id, context.Version(),
                RequestContracts.Decode<PricingRuleInput>(body), ct);
            context.Response.Headers.ETag = $"\"{rule.Version}\"";
            return Results.Ok(rule);
        }).ForOperation("updatePricing");
    }

    internal static AuthenticatedActor Actor(HttpContext context) => new(context.ActorId(),
        Guid.Parse(context.User.FindFirstValue("sid")!),
        context.User.FindFirstValue(ClaimTypes.Role)!,
        context.User.FindAll("permission").Select(c => c.Value).ToArray());
}
