using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;
using Nuqla.Infrastructure.Geography;

namespace Nuqla.Api.Geography;

public static class TrackingEndpoints
{
    // Registration is deliberately explicit and paired with the geography
    // migration. No production routes are advertised before that integration.
    public static IServiceCollection AddGeographyTracking(this IServiceCollection services,
        LocationAcceptancePolicy policy)
    {
        services.AddSingleton(policy);
        services.AddScoped<ITrackingRepository, TrackingRepository>();
        services.AddScoped<IZoneRepository, ZoneRepository>();
        services.AddScoped<IZoneCatalogReadFence, PostgresZoneCatalogReadFence>();
        services.AddScoped<IZoneEvidenceGuard, ZoneEvidenceGuard>();
        services.AddScoped<IPickupLocationReadFence, PostgresPickupLocationReadFence>();
        services.AddScoped<IPickupLocationCommitGuard, PickupLocationCommitGuard>();
        services.AddScoped<TrackingService>();
        services.AddScoped<ZoneService>();
        services.AddScoped<IFareGeography, FareGeographyService>();
        services.AddScoped<IFleetGeography, FleetGeographyService>();
        services.AddHttpClient<IRoadRouteProvider, GoogleRoadRouteProvider>(client =>
            client.Timeout = TimeSpan.FromSeconds(8)).RemoveAllLoggers();
        services.AddHttpClient<IRoadGeometryProvider, GoogleRoadRouteProvider>(client =>
            client.Timeout = TimeSpan.FromSeconds(8)).RemoveAllLoggers();
        return services;
    }

    // Legacy isolated qualification convenience. Never use for production:
    // use MapGeographyLocationUpdates and MapScopedZoneAdministration instead.
    public static void MapGeographyTracking(this IEndpointRouteBuilder app)
    {
        app.MapGeographyLocationUpdates();
        app.MapLegacyZoneQualification();
    }

    public static void MapGeographyLocationUpdates(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/captains/me/location", async (JsonElement body, HttpContext c, TrackingService service, CancellationToken ct) =>
        {
            await service.UpdateOwnLocationAsync(Actor(c), RequestContracts.Decode<LocationUpdate>(body), ct);
            return Results.NoContent();
        }).ForOperation("updateLocation").RequireRateLimiting("maps");
    }

    // Explicit integration only, after real fleet eligibility and live session
    // authority are qualified. Map instead of the isolated location route.
    public static IServiceCollection AddCoordinatedFleetLocationUpdates(this IServiceCollection services)
    {
        services.AddScoped<IFleetLocationTransaction, PostgresFleetLocationTransaction>();
        services.AddScoped<FleetLocationUpdateService>();
        return services;
    }

    public static void MapCoordinatedFleetLocationUpdates(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/captains/me/location", async (JsonElement body, HttpContext c,
            FleetLocationUpdateService service, CancellationToken ct) =>
        {
            await service.UpdateAsync(Actor(c), RequestContracts.Decode<LocationUpdate>(body), ct);
            return Results.NoContent();
        }).ForOperation("updateLocation").RequireRateLimiting("maps");
    }

    private static void MapLegacyZoneQualification(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/zones", async (HttpContext c, ZoneService service, Guid? cityId, string? cursor, int? limit, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(Actor(c), cityId, cursor, limit ?? 25, ct))).ForOperation("listZones");

        app.MapPost("/api/v1/zones", async (JsonElement body, HttpContext c, ZoneService service, CancellationToken ct) =>
            Versioned(c, await service.CreateAsync(Actor(c), RequestContracts.Decode<ZoneInput>(body),
                c.Request.Headers["Idempotency-Key"].ToString(), ct))).ForOperation("createZone");

        app.MapPut("/api/v1/zones/{id}", async (Guid id, JsonElement body, HttpContext c, ZoneService service, CancellationToken ct) =>
            Versioned(c, await service.UpdateAsync(Actor(c), id, RequestContracts.Decode<ZoneInput>(body), c.Version(), ct)))
            .ForOperation("updateZone");
    }

    // Production-intended opt-in; do not map alongside the legacy zone test routes.
    public static IServiceCollection AddScopedZoneAdministration<TAuthority>(this IServiceCollection services)
        where TAuthority : class, IZoneAdministrationAuthority
    {
        services.AddScoped<IZoneAdministrationAuthority,TAuthority>();
        services.AddScoped<ScopedZoneAdministrationService>();
        return services;
    }

    /// <summary>Zone editing with two-person approval, and the live fleet by zone.</summary>
    public static IServiceCollection AddZoneApprovalAndDemand(this IServiceCollection services, FleetDemandReadPolicy policy, TimeSpan presence)
    {
        services.AddScoped<ZoneApprovalService>();
        services.AddScoped<IZoneAdministrationAuthority>(sp => sp.GetRequiredService<ZoneApprovalService>());
        services.AddScoped<ScopedZoneAdministrationService>();
        services.AddSingleton(new FleetPresence(presence));
        return services.AddFleetDemandReads<LiveFleetDemand>(policy);
    }

    public static void MapZoneApprovalAndDemand(this IEndpointRouteBuilder app)
    {
        app.MapScopedZoneAdministration();
        app.MapFleetDemandReads();
        app.MapGet("/api/v1/zones/approval-requests", async (HttpContext c, ZoneApprovalService service, string? cursor, int? limit, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.ListAsync(Actor(c), cursor, limit ?? 25, ct));
        }).ForOperation("listZoneRequests");
        app.MapPost("/api/v1/zones/approval-requests", async (JsonElement body, HttpContext c, ZoneApprovalService service, CancellationToken ct) =>
            Results.Ok(await service.RequestAsync(Actor(c), RequestContracts.Decode<ZoneChangeRequest>(body),
                c.Request.Headers["Idempotency-Key"].ToString(), ct))).ForOperation("requestZoneApproval");
    }

    public static void MapScopedZoneAdministration(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/zones", async (HttpContext c, ScopedZoneAdministrationService service,
            Guid? cityId,string? cursor,int? limit,CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.ListAsync(Actor(c),cityId,cursor,limit??25,ct));
        }).ForOperation("listZones");
        app.MapPost("/api/v1/zones",async (JsonElement body,HttpContext c,ScopedZoneAdministrationService service,CancellationToken ct) =>
            Versioned(c,await service.CreateAsync(Actor(c),RequestContracts.Decode<ZoneInput>(body),
                c.Request.Headers["Idempotency-Key"].ToString(),ct))).ForOperation("createZone");
        app.MapPut("/api/v1/zones/{id}",async (Guid id,JsonElement body,HttpContext c,ScopedZoneAdministrationService service,CancellationToken ct) =>
            Versioned(c,await service.UpdateAsync(Actor(c),id,RequestContracts.Decode<ZoneInput>(body),c.Version(),ct)))
            .ForOperation("updateZone");
    }

    // No activation until the approved policy and scoped aggregate source exist.
    public static IServiceCollection AddFleetDemandReads<TAuthority>(this IServiceCollection services,
        FleetDemandReadPolicy approvedPolicy)
        where TAuthority : class, IFleetDemandAuthority
    {
        services.AddSingleton(approvedPolicy);
        services.AddScoped<IFleetDemandAuthority, TAuthority>();
        services.AddScoped<FleetDemandService>();
        return services;
    }

    public static void MapFleetDemandReads(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/fleet/snapshot", async (HttpContext c, FleetDemandService service, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.GetFleetSnapshotAsync(Actor(c), ct));
        }).ForOperation("getFleetSnapshot").RequireRateLimiting("maps");
        app.MapGet("/api/v1/demand-map", async (HttpContext c, FleetDemandService service, Guid? cityId, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.GetDemandMapAsync(Actor(c), cityId, ct));
        }).ForOperation("getDemandMap").RequireRateLimiting("maps");
    }

    // Explicit activation only with durable CAP/ID-02 resource scope.
    public static IServiceCollection AddCaptainLocationReads<TAuthority>(this IServiceCollection services)
        where TAuthority : class, ICaptainLocationAuthority
    {
        services.AddScoped<ICaptainLocationAuthority, TAuthority>();
        services.AddScoped<CaptainLocationService>();
        return services;
    }

    public static void MapCaptainLocationReads(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/captains/locations", async (HttpContext c, CaptainLocationService service,
            string? cursor, int? limit, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.ListAsync(Actor(c), cursor, limit ?? 25, ct));
        }).ForOperation("listCaptainLocations").RequireRateLimiting("maps");
    }

    // Explicit activation only after approved city data and current resource scope exist.
    public static IServiceCollection AddMapContext<TAuthority>(this IServiceCollection services)
        where TAuthority : class, ICityGeographyAuthority
    {
        services.AddScoped<ICityGeographyAuthority, TAuthority>();
        services.AddScoped<MapContextService>();
        return services;
    }

    public static void MapGeographyContext(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/locations/context", async (JsonElement body, HttpContext c, MapContextService service, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.ResolveAsync(Actor(c), RequestContracts.Decode<GeoPoint>(body), ct));
        }).ForOperation("getMapContext").RequireRateLimiting("maps");
    }

    // Explicit activation only after TRP-01/ID-02 supply the durable scoped authority.
    public static IServiceCollection AddTripTracking<TAuthority>(this IServiceCollection services)
        where TAuthority : class, ITripTrackingAuthority
    {
        services.AddScoped<ITripTrackingAuthority, TAuthority>();
        services.AddScoped<TripTrackingService>();
        return services;
    }

    public static void MapTripTracking(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/trips/{id}/location", async (Guid id, HttpContext c, TripTrackingService service, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.GetLocationAsync(Actor(c), id, ct));
        }).ForOperation("getTripLocation");

        app.MapGet("/api/v1/trips/{id}/route", async (Guid id, HttpContext c, TripTrackingService service, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            var route = await service.GetRouteAsync(Actor(c), id, ct);
            return Results.Ok(route);
        }).ForOperation("getTripRoute").RequireRateLimiting("maps");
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

    private static IResult Versioned(HttpContext context, Zone zone)
    {
        context.Response.Headers.ETag = $"\"{zone.Version}\"";
        return Results.Ok(zone);
    }
}
