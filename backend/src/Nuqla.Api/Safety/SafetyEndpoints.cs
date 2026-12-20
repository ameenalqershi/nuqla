using System.Security.Claims;
using System.Text.Json;
using Npgsql;
using Nuqla.Api.Http;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Safety;

namespace Nuqla.Api.Safety;

public static class SafetyEndpoints
{
    /// <summary>Safety:ShareUrl is the public address of this server's /share page.</summary>
    public static void AddSafety(this IServiceCollection services, IConfiguration section, bool workers, bool development)
    {
        if (!Uri.TryCreate(section["ShareUrl"], UriKind.Absolute, out var page) || page.Scheme != Uri.UriSchemeHttps && !development ||
            page.AbsolutePath != "/share" || page.Query.Length + page.Fragment.Length > 0)
            throw new InvalidOperationException("Safety:ShareUrl must be https://<domain>/share.");
        var lifetime = TimeSpan.FromSeconds(section.GetValue<int?>("ShareLifetimeSeconds") ?? 0);
        var margin = section.GetValue<int?>("DeviationMarginMeters") ?? 0;
        if (lifetime < TimeSpan.FromMinutes(10) || lifetime > TimeSpan.FromHours(24)) throw new InvalidOperationException("Safety:ShareLifetimeSeconds must be 600 to 86400.");
        if (margin is < 200 or > 20000) throw new InvalidOperationException("Safety:DeviationMarginMeters must be 200 to 20000.");
        services.AddSingleton(new TripSharePolicy(page, lifetime));
        services.AddSingleton(new RouteDeviationPolicy(margin));
        services.AddScoped<TripShareService>();
        services.AddScoped<IncidentService>();
        if (workers) services.AddHostedService<RouteDeviationWorker>();
    }

    public static void MapSafety(this IEndpointRouteBuilder app)
    {
        app.MapGet("/share", (HttpContext c) => SharePage.Write(c)).AllowAnonymous().ExcludeFromDescription();
        app.MapGet("/api/v1/shared-trip", async (HttpContext c, TripShareService service, string? token, CancellationToken ct) =>
        {
            NoStore(c);
            // The contract requires the token. A token that is wrong or ended still answers 410, telling nothing.
            if (string.IsNullOrEmpty(token)) throw AppFault.Invalid("رابط المشاركة ناقص");
            return Results.Ok(await service.ResolveAsync(token, ct));
        }).ForOperation("resolveSharedTrip").RequireRateLimiting("maps");
        app.MapPost("/api/v1/trips/{id:guid}/share", async (Guid id, HttpContext c, TripShareService service, CancellationToken ct) =>
        {
            NoStore(c);
            return Results.Ok(await service.ShareAsync(Actor(c), id, ct));
        }).ForOperation("shareTrip").RequireRateLimiting("maps");
        app.MapDelete("/api/v1/trips/{id:guid}/share", async (Guid id, HttpContext c, TripShareService service, CancellationToken ct) =>
        {
            await service.RevokeAsync(Actor(c), id, ct);
            return Results.NoContent();
        }).ForOperation("revokeShare");
        app.MapPost("/api/v1/incidents", async (JsonElement body, HttpContext c, IncidentService service, CancellationToken ct) =>
            Reply(c, await service.CreateAsync(Actor(c), RequestContracts.Decode<IncidentInput>(body), Key(c), ct))).ForOperation("createIncident");
        app.MapGet("/api/v1/incidents", async (HttpContext c, IncidentService service, string? cursor, int? limit, string? category, string? status, CancellationToken ct) =>
        {
            NoStore(c);
            return Results.Ok(await service.ListAsync(Actor(c), cursor, limit ?? 25, category, status, ct));
        }).ForOperation("listIncidents");
        app.MapGet("/api/v1/incidents/summary", async (HttpContext c, IncidentService service, CancellationToken ct) =>
        {
            NoStore(c);
            return Results.Ok(await service.SummaryAsync(Actor(c), ct));
        }).ForOperation("getSafetySummary");
        app.MapGet("/api/v1/incidents/{id:guid}", async (Guid id, HttpContext c, IncidentService service, CancellationToken ct) =>
            Reply(c, await service.GetAsync(Actor(c), id, ct))).ForOperation("getIncident");
        app.MapPost("/api/v1/incidents/{id:guid}/assignment", async (Guid id, JsonElement body, HttpContext c, IncidentService service, CancellationToken ct) =>
            Reply(c, await service.AssignAsync(Actor(c), id, RequestContracts.Decode<IncidentAssignment>(body), c.Version(), Key(c), ct))).ForOperation("assignIncident");
        app.MapPost("/api/v1/incidents/{id:guid}/decision", async (Guid id, JsonElement body, HttpContext c, IncidentService service, CancellationToken ct) =>
            Reply(c, await service.DecideAsync(Actor(c), id, RequestContracts.Decode<IncidentDecision>(body), c.Version(), Key(c), ct))).ForOperation("resolveIncident");
    }

    private static IResult Reply(HttpContext c, Incident incident)
    {
        NoStore(c);
        c.Response.Headers.ETag = $"\"{incident.Version}\"";
        return Results.Ok(incident);
    }
    private static void NoStore(HttpContext c) => c.Response.Headers.CacheControl = "no-store";
    private static string Key(HttpContext c) => c.Request.Headers["Idempotency-Key"].ToString();
    private static AuthenticatedActor Actor(HttpContext c) => new(c.ActorId(), Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!, c.User.FindAll("permission").Select(p => p.Value).ToArray());
}

internal sealed class RouteDeviationWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<RouteDeviationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IncidentService>().DetectDeviationsAsync(stoppingToken);
            }
            catch (Exception e) when (e is NpgsqlException or TimeoutException or InvalidOperationException { InnerException: NpgsqlException } or Microsoft.EntityFrameworkCore.DbUpdateException)
            {
                logger.LogWarning("Route deviation check deferred by a database failure");
            }
            // Anything else is logged and tried again on the next tick: one bad record must not stop the server.
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Route deviation check failed with {Error}; it runs again on the next tick", e.GetType().Name);
            }
        }
    }
}
