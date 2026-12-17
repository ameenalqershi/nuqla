using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Api.Fleet;

/// <summary>Explicit registration, pending serial production schema/composition handoff.
/// Only catalog routes independent of CAP-01 and sensitive approval are mapped here.
/// Duty, approval and administrative mutation endpoints remain disabled until their
/// authoritative dependencies and unified Captain version are available.</summary>
public static class FleetEndpoints
{
    public static IServiceCollection AddFleetCatalog(this IServiceCollection services)
    {
        services.AddScoped<IFleetDutyStore>(sp => new EfFleetDutyStore(sp.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<IFleetCatalogStore>(sp => new EfFleetCatalogStore(sp.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<FleetCatalogService>();
        return services;
    }

    public static void MapFleetCatalog(this IEndpointRouteBuilder app)
    {
        app.MapFleetCategoryCatalog();
        app.MapOwnFleetVehicle();
    }

    // Independent activation candidate. The serial composition owner can
    // enable catalog reads without exposing the vehicle mutation.
    public static void MapFleetCategoryCatalog(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/vehicle-categories", async (HttpContext c, FleetCatalogService service,
            string? cursor, int? limit, CancellationToken ct) =>
        {
            var page = await service.ListCategoriesAsync(Actor(c), cursor, limit ?? 25, ct);
            // Hosts without category editing have no approval service and no pending changes.
            return Results.Ok(c.RequestServices.GetService<CategoryApprovalService>() is { } approvals
                ? await approvals.DescribeAsync(Actor(c), page, ct) : page);
        })
            .ForOperation("listCategories");
    }

    public static void MapOwnFleetVehicle(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/captains/me/vehicle", async (JsonElement body, HttpContext c,
            FleetCatalogService service, CancellationToken ct) =>
        {
            var vehicle = await service.UpdateOwnVehicleAsync(Actor(c),
                RequestContracts.Decode<VehicleInput>(body), c.Version(), ct);
            c.Response.Headers.ETag = $"\"{vehicle.Version}\"";
            return Results.Ok(vehicle);
        }).ForOperation("updateVehicle");
    }

    // Explicit opt-in: caller must register a durable IFleetVehicleReadAuthority.
    // Keep separate from public category/own vehicle catalog registration.
    public static IServiceCollection AddScopedFleetVehicleReader(this IServiceCollection services)
    {
        services.AddScoped<ScopedFleetVehicleReader>();
        return services;
    }

    public static void MapScopedFleetVehicleReader(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/vehicles", async (HttpContext c, ScopedFleetVehicleReader service,
            string? cursor, int? limit, Guid? cityId, Guid? categoryId, string? documentStatus,
            CancellationToken ct) => Results.Ok(await service.ListAsync(Actor(c),
                new FleetVehicleFilter(cityId, categoryId, documentStatus), cursor, limit ?? 25, ct)))
            .ForOperation("listVehicles");
    }

    // Sensitive review remains independently opt-in, requiring real CAP-01
    // and ID-02 authorities in the caller's scoped composition.
    public static IServiceCollection AddFleetVehicleReview(this IServiceCollection services)
    {
        services.AddScoped<FleetVehicleReviewParticipant>();
        services.AddScoped<FleetVehicleReviewCommand>();
        return services;
    }

    public static void MapFleetVehicleReview(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/vehicles/{id:guid}/decision", async (Guid id, JsonElement body,
            HttpContext c, FleetVehicleReviewCommand command, CancellationToken ct) =>
        {
            var vehicle = await command.ExecuteAsync(Actor(c), id, c.Version(),
                RequestContracts.Decode<Decision>(body), c.Request.Headers["Idempotency-Key"].ToString(), ct);
            c.Response.Headers.ETag = $"\"{vehicle.Version}\"";
            return Results.Ok(vehicle);
        }).ForOperation("reviewVehicle");
    }

    /// <summary>Category editing with two-person approval.</summary>
    public static IServiceCollection AddFleetCategoryApproval(this IServiceCollection services)
    {
        services.AddScoped<CategoryApprovalService>();
        services.AddScoped<IFleetCategoryAdministrationAuthority>(sp => sp.GetRequiredService<CategoryApprovalService>());
        return services.AddScopedFleetCategoryAdministration();
    }

    public static void MapFleetCategoryApproval(this IEndpointRouteBuilder app)
    {
        app.MapScopedFleetCategoryAdministration();
        app.MapPost("/api/v1/vehicle-categories/{id:guid}/approval-requests", async (Guid id, JsonElement body,
            HttpContext c, CategoryApprovalService service, CancellationToken ct) =>
            Results.Ok(await service.RequestAsync(Actor(c), id, RequestContracts.Decode<VehicleCategoryInput>(body),
                c.Version(), c.Request.Headers["Idempotency-Key"].ToString(), ct)))
            .ForOperation("requestCategoryApproval");
    }

    public static IServiceCollection AddScopedFleetCategoryAdministration(this IServiceCollection services)
    {
        services.AddScoped<ScopedFleetCategoryCommand>();
        return services;
    }

    public static void MapScopedFleetCategoryAdministration(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/vehicle-categories/{id:guid}", async (Guid id, JsonElement body,
            HttpContext c, ScopedFleetCategoryCommand command, CancellationToken ct) =>
        {
            var category = await command.ExecuteAsync(Actor(c), id, c.Version(),
                RequestContracts.Decode<VehicleCategoryInput>(body), ct);
            c.Response.Headers.ETag = $"\"{category.Version}\"";
            return Results.Ok(category);
        }).ForOperation("updateCategory");
    }

    private static AuthenticatedActor Actor(HttpContext c)
    {
        var user = c.User;
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) || id == Guid.Empty ||
            !Guid.TryParse(user.FindFirstValue("sid"), out var session) || session == Guid.Empty)
            throw AppFault.Forbidden();
        return new(id, session, user.FindFirstValue(ClaimTypes.Role) ?? "",
            user.FindAll("permission").Select(p => p.Value).ToArray());
    }
}
