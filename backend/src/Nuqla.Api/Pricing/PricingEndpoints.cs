using System.Security.Claims;
using System.Text.Json;
using Nuqla.Contracts.V1;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;

namespace Nuqla.Api.Pricing;

public static class PricingEndpoints
{
    public static void MapPricing(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/pricing-rules", async (HttpContext context, PricingService service,
            string? cursor, int? limit, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(Actor(context), cursor, limit ?? 25, ct)))
            .ForOperation("listPricing");
    }

    // Explicit opt-in; do not add to Program or implemented manifest until the
    // real scoped independent approval/audit authority is qualified.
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
