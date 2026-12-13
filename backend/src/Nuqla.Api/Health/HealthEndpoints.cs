using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Nuqla.Contracts.V1;
namespace Nuqla.Api.Health;

public static class HealthEndpoints
{
    public static void MapNuqlaHealth(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/health", () => TypedResults.Ok(new Nuqla.Contracts.V1.Health("ok"))).AllowAnonymous();
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();
    }
}
