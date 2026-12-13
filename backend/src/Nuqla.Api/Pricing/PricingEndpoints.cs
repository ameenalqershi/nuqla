using System.Security.Claims;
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

    private static AuthenticatedActor Actor(HttpContext context) => new(context.ActorId(),
        Guid.Parse(context.User.FindFirstValue("sid")!),
        context.User.FindFirstValue(ClaimTypes.Role)!,
        context.User.FindAll("permission").Select(c => c.Value).ToArray());
}
