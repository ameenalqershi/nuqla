using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;

namespace Nuqla.Api.Reporting;

/// <summary>Opt-in route definitions. Activate only after coordinated policy,
/// source, private download provider, and migration qualification.</summary>
public static class ReportingEndpoints
{
    public static void MapReportingQueries(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/reports/query", async (JsonElement body, HttpContext c,
            ReportQueryService service, string? cursor, int? limit, CancellationToken ct) =>
            Results.Ok(await service.QueryAsync(Actor(c), RequestContracts.Decode<ReportRequest>(body),
                cursor, limit ?? 25, ct))).ForOperation("queryReport");
        app.MapPost("/api/v1/reports/trips/summary", async (JsonElement body, HttpContext c,
            TripReportService service, CancellationToken ct) =>
            Results.Ok(await service.GetAsync(Actor(c), RequestContracts.Decode<ReportFilter>(body), ct)))
            .ForOperation("getTripReport");
    }

    public static void MapOperationalReports(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/reports/revenue/summary", async (JsonElement body, HttpContext c,
            OperationalReportService service, CancellationToken ct) =>
            Results.Ok(await service.RevenueAsync(Actor(c), RequestContracts.Decode<ReportFilter>(body), ct)))
            .ForOperation("getRevenueReport");
        app.MapPost("/api/v1/reports/payments/summary", async (JsonElement body, HttpContext c,
            OperationalReportService service, CancellationToken ct) =>
            Results.Ok(await service.PaymentsAsync(Actor(c), RequestContracts.Decode<ReportFilter>(body), ct)))
            .ForOperation("getPaymentReport");
        app.MapPost("/api/v1/reports/captains/summary", async (JsonElement body, HttpContext c,
            OperationalReportService service, CancellationToken ct) =>
            Results.Ok(await service.CaptainsAsync(Actor(c), RequestContracts.Decode<ReportFilter>(body), ct)))
            .ForOperation("getCaptainReport");
        app.MapPost("/api/v1/reports/riders/summary", async (JsonElement body, HttpContext c,
            OperationalReportService service, CancellationToken ct) =>
            Results.Ok(await service.RidersAsync(Actor(c), RequestContracts.Decode<ReportFilter>(body), ct)))
            .ForOperation("getRiderReport");
    }

    public static void MapReportingDashboard(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/dashboard", async (HttpContext c, DashboardReportService service, CancellationToken ct) =>
            Results.Ok(await service.DashboardAsync(Actor(c), ct))).ForOperation("getDashboard");
        app.MapGet("/api/v1/events", async (HttpContext c, DashboardReportService service,
            string? cursor, int? limit, CancellationToken ct) =>
            Results.Ok(await service.EventsAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listEvents");
        app.MapPost("/api/v1/reports/summary", async (JsonElement body, HttpContext c,
            DashboardReportService service, CancellationToken ct) =>
            Results.Ok(await service.SummaryAsync(Actor(c), RequestContracts.Decode<ReportRequest>(body), ct)))
            .ForOperation("getReportSummary");
        app.MapGet("/api/v1/demand-forecast", async (HttpContext c, DashboardReportService service,
            Guid? cityId, CancellationToken ct) =>
            Results.Ok(await service.ForecastAsync(Actor(c), cityId, ct))).ForOperation("getDemandForecast");
        app.MapGet("/api/v1/dashboard/analytics", async (HttpContext c, DashboardReportService service,
            Guid? cityId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) =>
            Results.Ok(await service.AnalyticsAsync(Actor(c), cityId, from, to, ct))).ForOperation("getAnalyticsSummary");
    }

    public static void MapReportingExports(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/reports/exports", async (JsonElement body, HttpContext c,
            ReportExportService service, CancellationToken ct) =>
            Results.Ok(await service.CreateAsync(Actor(c), RequestContracts.Decode<ReportRequest>(body), Key(c), ct)))
            .ForOperation("createExport");
        app.MapGet("/api/v1/reports/exports/{id:guid}", async (Guid id, HttpContext c,
            ReportExportService service, CancellationToken ct) =>
            Results.Ok(await service.GetAsync(Actor(c), id, ct))).ForOperation("getExport");
    }

    internal static AuthenticatedActor Actor(HttpContext c)
    {
        if (!Guid.TryParse(c.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) || id == Guid.Empty ||
            !Guid.TryParse(c.User.FindFirstValue("sid"), out var session) || session == Guid.Empty)
            throw new AppFault(401, "authentication_required", "جلسة غير صالحة");
        return new(id, session, c.User.FindFirstValue(ClaimTypes.Role) ?? "",
            c.User.FindAll("permission").Select(p => p.Value).ToArray());
    }

    private static string Key(HttpContext c)
    {
        var values = c.Request.Headers["Idempotency-Key"];
        if (values.Count != 1 || values[0] is not { Length: >= 16 and <= 128 } key ||
            key.Any(ch => ch is < '!' or > '~'))
            throw AppFault.Invalid("يلزم مفتاح طلب صالح لمنع تكرار العملية");
        return key;
    }
}
