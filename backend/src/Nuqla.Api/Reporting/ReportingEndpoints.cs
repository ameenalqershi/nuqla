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
    private sealed record ReportingOperation(string Id);

    // Explicit allow-list for phased qualification. An empty selection maps
    // nothing. Validate the entire selection before adding any route.
    // This checks DI presence, not production authority, policy or UI acceptance.
    public static void MapReportingOperations(this IEndpointRouteBuilder app, params string[] operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        var selected = operations.ToArray();
        if (selected.Distinct(StringComparer.Ordinal).Count() != selected.Length)
            throw new ArgumentException("Duplicate reporting operation.", nameof(operations));
        var services = app.ServiceProvider.GetRequiredService<IServiceProviderIsService>();
        var existing = app.DataSources.SelectMany(x => x.Endpoints)
            .Select(x => x.Metadata.GetMetadata<ReportingOperation>()?.Id)
            .Where(x => x is not null).ToHashSet(StringComparer.Ordinal);
        foreach (var operation in selected)
        {
            var required = operation switch
            {
                "queryReport" => typeof(ReportQueryService),
                "getTripReport" => typeof(TripReportService),
                "getRevenueReport" => typeof(OperationalReportService),
                "getPaymentReport" => typeof(OperationalReportService),
                "getCaptainReport" => typeof(OperationalReportService),
                "getRiderReport" => typeof(OperationalReportService),
                "getDashboard" => typeof(DashboardReportService),
                "listEvents" => typeof(DashboardReportService),
                "getReportSummary" => typeof(DashboardReportService),
                "getDemandForecast" => typeof(DashboardReportService),
                "getAnalyticsSummary" => typeof(DashboardReportService),
                "createExport" => typeof(ReportExportService),
                "getExport" => typeof(ReportExportService),
                _ => throw new ArgumentException("Unknown reporting operation.", nameof(operations))
            };
            if (existing.Contains(operation))
                throw new InvalidOperationException($"Reporting operation already mapped: {operation}.");
            if (!services.IsService(required))
                throw new InvalidOperationException($"Reporting operation requires {required.Name}: {operation}.");
            if (operation == "getDemandForecast" && !services.IsService(typeof(ForecastPolicy)))
                throw new InvalidOperationException("An explicit forecast policy is required.");
        }
        foreach (var operation in selected) MapOne(app, operation);
    }

    public static void MapFinancialDashboard(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/dashboard/financial", async (HttpContext c, Nuqla.Infrastructure.Reporting.LiveReportSource source,
            Guid? cityId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await source.FinancialAsync(Actor(c), cityId, from, to, ct));
        }).ForOperation("getFinancialDashboard");

    public static void MapReportingQueries(this IEndpointRouteBuilder app) =>
        app.MapReportingOperations("queryReport", "getTripReport");
    public static void MapOperationalReports(this IEndpointRouteBuilder app) =>
        app.MapReportingOperations("getRevenueReport", "getPaymentReport", "getCaptainReport", "getRiderReport");
    public static void MapReportingDashboard(this IEndpointRouteBuilder app) =>
        app.MapReportingOperations("getDashboard", "listEvents", "getReportSummary", "getDemandForecast", "getAnalyticsSummary");
    public static void MapReportingExports(this IEndpointRouteBuilder app) =>
        app.MapReportingOperations("createExport", "getExport");

    private static void MapOne(IEndpointRouteBuilder app, string operation)
    {
        switch (operation)
        {
            case "queryReport":
                app.MapPost("/api/v1/reports/query", async (JsonElement body, HttpContext c,
                    ReportQueryService service, string? cursor, int? limit, CancellationToken ct) =>
                    Results.Ok(await service.QueryAsync(Actor(c), RequestContracts.Decode<ReportRequest>(body),
                        cursor, limit ?? 25, ct))).ForOperation("queryReport").WithMetadata(new ReportingOperation(operation));
                break;
            case "getTripReport":
                app.MapPost("/api/v1/reports/trips/summary", async (JsonElement body, HttpContext c,
                    TripReportService service, CancellationToken ct) =>
                    Results.Ok(await service.GetAsync(Actor(c), RequestContracts.Decode<ReportFilter>(body), ct)))
                    .ForOperation("getTripReport").WithMetadata(new ReportingOperation(operation));
                break;
            case "getRevenueReport":
                app.MapPost("/api/v1/reports/revenue/summary", async (JsonElement body, HttpContext c,
                    OperationalReportService service, CancellationToken ct) =>
                    Results.Ok(await service.RevenueAsync(Actor(c), RequestContracts.Decode<ReportFilter>(body), ct)))
                    .ForOperation("getRevenueReport").WithMetadata(new ReportingOperation(operation));
                break;
            case "getPaymentReport":
                app.MapPost("/api/v1/reports/payments/summary", async (JsonElement body, HttpContext c,
                    OperationalReportService service, CancellationToken ct) =>
                    Results.Ok(await service.PaymentsAsync(Actor(c), RequestContracts.Decode<ReportFilter>(body), ct)))
                    .ForOperation("getPaymentReport").WithMetadata(new ReportingOperation(operation));
                break;
            case "getCaptainReport":
                app.MapPost("/api/v1/reports/captains/summary", async (JsonElement body, HttpContext c,
                    OperationalReportService service, CancellationToken ct) =>
                    Results.Ok(await service.CaptainsAsync(Actor(c), RequestContracts.Decode<ReportFilter>(body), ct)))
                    .ForOperation("getCaptainReport").WithMetadata(new ReportingOperation(operation));
                break;
            case "getRiderReport":
                app.MapPost("/api/v1/reports/riders/summary", async (JsonElement body, HttpContext c,
                    OperationalReportService service, CancellationToken ct) =>
                    Results.Ok(await service.RidersAsync(Actor(c), RequestContracts.Decode<ReportFilter>(body), ct)))
                    .ForOperation("getRiderReport").WithMetadata(new ReportingOperation(operation));
                break;
            case "getDashboard":
                app.MapGet("/api/v1/dashboard", async (HttpContext c, DashboardReportService service, CancellationToken ct) =>
                    Results.Ok(await service.DashboardAsync(Actor(c), ct))).ForOperation("getDashboard").WithMetadata(new ReportingOperation(operation));
                break;
            case "listEvents":
                app.MapGet("/api/v1/events", async (HttpContext c, DashboardReportService service,
                    string? cursor, int? limit, CancellationToken ct) =>
                    Results.Ok(await service.EventsAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listEvents").WithMetadata(new ReportingOperation(operation));
                break;
            case "getReportSummary":
                app.MapPost("/api/v1/reports/summary", async (JsonElement body, HttpContext c,
                    DashboardReportService service, CancellationToken ct) =>
                    Results.Ok(await service.SummaryAsync(Actor(c), RequestContracts.Decode<ReportRequest>(body), ct)))
                    .ForOperation("getReportSummary").WithMetadata(new ReportingOperation(operation));
                break;
            case "getDemandForecast":
                app.MapGet("/api/v1/demand-forecast", async (HttpContext c, DashboardReportService service,
                    Guid? cityId, CancellationToken ct) =>
                    Results.Ok(await service.ForecastAsync(Actor(c), cityId, ct))).ForOperation("getDemandForecast").WithMetadata(new ReportingOperation(operation));
                break;
            case "getAnalyticsSummary":
                app.MapGet("/api/v1/dashboard/analytics", async (HttpContext c, DashboardReportService service,
                    Guid? cityId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) =>
                    Results.Ok(await service.AnalyticsAsync(Actor(c), cityId, from, to, ct))).ForOperation("getAnalyticsSummary").WithMetadata(new ReportingOperation(operation));
                break;
            case "createExport":
                app.MapPost("/api/v1/reports/exports", async (JsonElement body, HttpContext c,
                    ReportExportService service, CancellationToken ct) =>
                    Results.Ok(await service.CreateAsync(Actor(c), RequestContracts.Decode<ReportRequest>(body), Key(c), ct)))
                    .ForOperation("createExport").WithMetadata(new ReportingOperation(operation));
                break;
            case "getExport":
                app.MapGet("/api/v1/reports/exports/{id:guid}", async (Guid id, HttpContext c,
                    ReportExportService service, CancellationToken ct) =>
                    Results.Ok(await service.GetAsync(Actor(c), id, ct))).ForOperation("getExport").WithMetadata(new ReportingOperation(operation));
                break;
            default: throw new ArgumentException("Unknown reporting operation.", nameof(operation));
        }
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
