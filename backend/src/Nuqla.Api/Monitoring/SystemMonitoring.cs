using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Api.CaptainOnboarding;
using Nuqla.Api.Http;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Monitoring;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Api.Monitoring;

/// <summary>Which services this deployment has been given.</summary>
public sealed record ConfiguredServices(bool Workers, bool Sms, bool Push);

/// <summary>The original control screens 47 and 66.</summary>
public static class SystemMonitoring
{
    public static void AddSystemMonitoring(this WebApplicationBuilder builder, bool workers)
    {
        builder.Services.AddSingleton<ServiceHealth>();
        builder.Services.AddTransient<ProviderCallObserver>();
        builder.Services.ConfigureHttpClientDefaults(http => http.AddHttpMessageHandler<ProviderCallObserver>());
        builder.Services.AddSingleton(new ConfiguredServices(workers,
            builder.Configuration["Sms:Provider"] is { Length: > 0 } sms && sms != "Development",
            builder.Configuration.GetValue<bool?>("Push:Enabled") == true));
        builder.Services.AddScoped<SystemStatusService>();
        builder.Services.AddScoped<SecurityPolicyService>();
    }

    public static void MapSystemMonitoring(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/system/status", async (HttpContext c, SystemStatusService s, CancellationToken ct) =>
            Private(c, await s.GetAsync(CaptainDocumentRegistration.Actor(c), ct))).ForOperation("systemStatus");
        app.MapGet("/api/v1/security/policy", async (HttpContext c, SecurityPolicyService s, CancellationToken ct) =>
            Policy(c, await s.GetAsync(CaptainDocumentRegistration.Actor(c), ct))).ForOperation("getSecurityPolicy");
        app.MapPut("/api/v1/security/policy", async (HttpContext c, JsonElement body, SecurityPolicyService s, CancellationToken ct) =>
            Policy(c, await s.UpdateAsync(CaptainDocumentRegistration.Actor(c), RequestContracts.Decode<SecurityPolicyInput>(body), c.Version(),
                c.Request.Headers["Idempotency-Key"].ToString(), ct))).ForOperation("updateSecurityPolicy");
    }

    private static IResult Policy(HttpContext c, SecurityPolicy value)
    {
        c.Response.Headers.ETag = $"\"{value.Version}\"";
        return Private(c, value);
    }

    private static IResult Private<T>(HttpContext c, T value)
    {
        c.Response.Headers.CacheControl = "no-store";
        return Results.Ok(value);
    }
}

public sealed class SystemStatusService(NuqlaDbContext db, ServiceHealth health, ConfiguredServices configured, TimeProvider clock,
    Nuqla.Application.Payments.IPaymentGateway? gateway = null)
{
    private const string Permission = "adm-02.systemStatus", PushEvent = "support.notice.push.requested";
    private static readonly TimeSpan WorkerSilence = TimeSpan.FromMinutes(1);

    public async Task<SystemStatus> GetAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        if (actor.Role != "control" || !actor.Permissions.Contains(Permission, StringComparer.Ordinal) ||
            !await db.Set<StaffAssignment>().AsNoTracking().AnyAsync(a => a.ActorId == actor.Id, ct)) throw AppFault.Forbidden();
        var now = clock.GetUtcNow();
        // Without push, phone notices are kept for the inbox and nothing waits to be sent.
        var pending = await db.OutboxMessages.AsNoTracking().CountAsync(m => m.PublishedAt == null && (configured.Push || m.EventType != PushEvent), ct);
        var booking = configured.Workers && now - health.LastSuccess("booking") > WorkerSilence ? "unavailable" : health.Status("booking");
        ServiceStatus[] services =
        [
            new("booking", booking),
            new("maps", health.Status("maps")),
            new("payments", await PaymentsAsync(ct)),
            new("push", configured.Push ? health.Status("push") : "unavailable"),
            new("sms", configured.Sms ? health.Status("sms") : "unavailable"),
        ];
        var running = services.Where(s => s.ServiceName is "booking" or "maps" || s.ServiceName == "push" && configured.Push || s.ServiceName == "sms" && configured.Sms);
        var overall = booking == "unavailable" ? "unavailable" : running.Any(s => s.Status != "healthy") ? "degraded" : "healthy";
        return new(Status: overall, CheckedAt: now, Services: services, PendingJobs: pending, LastIncidentSummary: Describe(health.LastIncident()));
    }

    /// <summary>Unavailable without a provider that takes new payments, and degraded while some of them are switched off.</summary>
    private async Task<string> PaymentsAsync(CancellationToken ct)
    {
        if (gateway is null) return "unavailable";
        var off = await db.Set<Nuqla.Domain.Payments.ProviderSwitch>().Where(s => !s.Enabled).Select(s => s.ProviderId).ToListAsync(ct);
        var open = gateway.Providers.Count(p => !off.Contains(p.Id));
        return open == 0 ? "unavailable" : open == gateway.Providers.Count ? "healthy" : "degraded";
    }

    private static string? Describe(ServiceHealth.Incident? incident)
    {
        if (incident is null) return null;
        var name = incident.Service switch { "booking" => "خدمة الحجز", "maps" => "خدمة المواقع", "push" => "الإشعارات", _ => "رسائل التحقق" };
        // Yemen has no daylight saving.
        var at = incident.At.ToOffset(TimeSpan.FromHours(3));
        return FormattableString.Invariant($"{name} • {at.Day}/{at.Month} {at:HH:mm} • {(incident.Over ? "عادت للعمل" : "ما زالت متعثرة")}");
    }
}
