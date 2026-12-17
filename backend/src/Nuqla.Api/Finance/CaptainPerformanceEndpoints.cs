using System.Security.Claims;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Infrastructure.Finance;

namespace Nuqla.Api.Finance;

public static class CaptainPerformanceEndpoints
{
    public static void MapCaptainPerformance(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/captains/me/performance", async (HttpContext c, DateTimeOffset? from, DateTimeOffset? to, CaptainPerformanceService s, CancellationToken ct) =>
            Results.Ok(await s.ReadAsync(Actor(c), from, to, ct))).ForOperation("getCaptainPerformance");
        app.MapGet("/api/v1/captains/me/last-shift", async (HttpContext c, CaptainPerformanceService s, CancellationToken ct) =>
            Results.Ok(await s.LastShiftAsync(Actor(c), ct))).ForOperation("getLastShift");
    }

    private static AuthenticatedActor Actor(HttpContext c) => new(c.ActorId(), Guid.Parse(c.User.FindFirstValue("sid")!), c.User.FindFirstValue(ClaimTypes.Role)!, []);
}
