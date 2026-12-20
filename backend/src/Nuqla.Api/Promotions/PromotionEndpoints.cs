using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nuqla.Api.Http;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Promotions;

namespace Nuqla.Api.Promotions;

/// <summary>Prepared handlers, not production registration. Activate each group only after
/// its real storage, sources, policy and operation-manifest qualification.</summary>
public static class PromotionEndpoints
{
    /// <summary>Opt-in catalog registration. Shared migration/composition owner must
    /// qualify schema and approved quotas before calling this; does not register coupon,
    /// trip or financial services and does not change Program or contract manifest.</summary>
    public static IServiceCollection AddPromotionCatalog(this IServiceCollection services, PromotionQuotaPolicy quotas)
    {
        ArgumentNullException.ThrowIfNull(quotas);
        if (quotas.TotalQuota is <= 0 || quotas.PerActorQuota is <= 0)
            throw new ArgumentOutOfRangeException(nameof(quotas));
        services.AddSingleton(quotas);
        services.AddScoped<IPromotionCatalogRepository>(sp =>
            new PromotionCatalogRepository(sp.GetRequiredService<NuqlaDbContext>(),
                sp.GetService<Nuqla.Infrastructure.CaptainOnboarding.CaptainRegistrationPolicy>()));
        services.AddScoped<PromotionCatalogService>();
        return services;
    }

    /// <summary>Opt-in referral-only composition; caller must qualify schema, actual
    /// signup integration and explicit share/attribution policy before activation.
    /// No trip or financial dependencies are registered.</summary>
    public static IServiceCollection AddReferralParticipants(this IServiceCollection services,
        ReferralSharePolicy share, TimeSpan attributionWindow)
    {
        ArgumentNullException.ThrowIfNull(share);
        if (attributionWindow <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(attributionWindow));
        services.AddSingleton(share);
        services.AddScoped(sp => new ReferralProfileStore(sp.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<IReferralProfileStore>(sp => sp.GetRequiredService<ReferralProfileStore>());
        services.AddScoped<IReferralReader>(sp => sp.GetRequiredService<ReferralProfileStore>());
        services.AddScoped<IReferralAttributionRepository>(sp => sp.GetRequiredService<ReferralProfileStore>());
        services.AddScoped<IReferralIdentitySource>(sp => new ReferralIdentitySource(sp.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<ReferralProvisioningParticipant>();
        services.AddScoped<ReferralReadService>();
        services.AddScoped<ReferralSignupWorkflow>();
        services.AddScoped(sp => new ReferralSignupParticipant(
            sp.GetRequiredService<IReferralAttributionRepository>(),
            sp.GetRequiredService<IReferralIdentitySource>(), sp.GetRequiredService<TimeProvider>(), attributionWindow));
        return services;
    }

    /// <summary>Opt-in progress read composition. The host must supply real, scoped
    /// completed-trip authority. Reading configured rewards does not require a ledger.</summary>
    public static IServiceCollection AddIncentiveProgress(this IServiceCollection services)
    {
        services.TryAddScoped<EngagementRepository>(sp => new(
            sp.GetRequiredService<NuqlaDbContext>(), sp.GetRequiredService<IIncentiveTripSource>()));
        services.TryAddScoped<IIncentiveReader>(sp => sp.GetRequiredService<EngagementRepository>());
        services.TryAddScoped<IncentiveReadService>();
        return services;
    }

    /// <summary>Opt-in trusted settlement participant; requires actual trip and ledger
    /// authorities and the caller's transaction. Does not register any public write route.</summary>
    public static IServiceCollection AddIncentiveSettlement(this IServiceCollection services)
    {
        services.TryAddScoped<EngagementRepository>(sp => new(
            sp.GetRequiredService<NuqlaDbContext>(), sp.GetRequiredService<IIncentiveTripSource>()));
        services.TryAddScoped<IIncentiveSettlementRepository>(sp => sp.GetRequiredService<EngagementRepository>());
        services.TryAddScoped<IncentiveSettlementParticipant>();
        return services;
    }

    /// <summary>Only the persisted binding lookup for an ordered pricing booking guard.
    /// The caller still owns the transaction and must enforce redemption when a binding exists.</summary>
    public static IServiceCollection AddCouponBindingStore(this IServiceCollection services)
    {
        services.TryAddScoped<ICouponQuoteBindingStore>(sp =>
            new CouponQuoteBindingStore(sp.GetRequiredService<NuqlaDbContext>()));
        return services;
    }

    /// <summary>Opt-in coupon participants. Requires real trip and quote authorities supplied
    /// by the host, and explicitly approved rounding. No financial policy, endpoint activation
    /// or independent transaction is introduced by this composition.</summary>
    public static IServiceCollection AddCouponParticipants(this IServiceCollection services,
        DiscountRounding rounding)
    {
        if (!Enum.IsDefined(rounding)) throw new ArgumentOutOfRangeException(nameof(rounding));
        // A second registration must not silently retain an earlier rounding policy
        // or mix separately registered preview and redemption participants.
        if (services.Any(d => d.ServiceType == typeof(PromotionRepository) ||
            d.ServiceType == typeof(ICouponCheckReader) ||
            d.ServiceType == typeof(ICouponBookingRepository) ||
            d.ServiceType == typeof(CouponCheckService) ||
            d.ServiceType == typeof(CouponBookingService) ||
            d.ServiceType == typeof(PersistedCouponBookingParticipant)))
            throw new InvalidOperationException("Coupon participants already configured or conflicting registration present.");
        services.AddCouponBindingStore();
        services.TryAddScoped<PromotionRepository>(sp => new(
            sp.GetRequiredService<NuqlaDbContext>(),
            sp.GetRequiredService<IRiderCouponTripFactsSource>(),
            sp.GetRequiredService<ICouponQuoteFactsSource>()));
        services.TryAddScoped<ICouponCheckReader>(sp => sp.GetRequiredService<PromotionRepository>());
        services.TryAddScoped<ICouponBookingRepository>(sp => sp.GetRequiredService<PromotionRepository>());
        services.TryAddScoped<CouponCheckService>(sp => new(
            sp.GetRequiredService<ICouponCheckReader>(), sp.GetRequiredService<TimeProvider>(), rounding));
        services.TryAddScoped<CouponBookingService>(sp => new(
            sp.GetRequiredService<ICouponBookingRepository>(), sp.GetRequiredService<TimeProvider>(), rounding));
        services.TryAddScoped<PersistedCouponBookingParticipant>();
        return services;
    }

    private sealed record PromotionOperation(string Id);

    /// <summary>Explicit per-operation opt-in for phased qualification. Validate the
    /// entire selection before mapping routes. DI presence is not acceptance of
    /// underlying authorities, commercial policy or production readiness.</summary>
    public static void MapPromotionOperations(this IEndpointRouteBuilder app, params string[] operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        var selected = operations.ToArray();
        if (selected.Distinct(StringComparer.Ordinal).Count() != selected.Length)
            throw new ArgumentException("Duplicate promotion operation.", nameof(operations));
        var services = app.ServiceProvider.GetRequiredService<IServiceProviderIsService>();
        var existing = app.DataSources.SelectMany(x => x.Endpoints)
            .Select(x => x.Metadata.GetMetadata<PromotionOperation>()?.Id)
            .Where(x => x is not null).ToHashSet(StringComparer.Ordinal);
        foreach (var operation in selected)
        {
            var required = operation switch
            {
                "listPromotions" or "createPromotion" or "updatePromotion" => typeof(PromotionCatalogService),
                "checkCoupon" => typeof(CouponCheckService),
                "getReferral" => typeof(ReferralReadService),
                "listIncentives" => typeof(IncentiveReadService),
                _ => throw new ArgumentException("Unknown promotion operation.", nameof(operations))
            };
            if (existing.Contains(operation))
                throw new InvalidOperationException($"Promotion operation already mapped: {operation}.");
            if (!services.IsService(required))
                throw new InvalidOperationException($"Promotion operation requires {required.Name}: {operation}.");
        }
        foreach (var operation in selected) MapOne(app, operation);
    }

    public static void MapPromotionCatalog(this IEndpointRouteBuilder app) =>
        app.MapPromotionOperations("listPromotions", "createPromotion", "updatePromotion");

    public static void MapCouponChecks(this IEndpointRouteBuilder app) =>
        app.MapPromotionOperations("checkCoupon");

    public static void MapReferralReads(this IEndpointRouteBuilder app) =>
        app.MapPromotionOperations("getReferral");

    public static void MapIncentiveReads(this IEndpointRouteBuilder app) =>
        app.MapPromotionOperations("listIncentives");

    private static void MapOne(IEndpointRouteBuilder app, string operation)
    {
        switch (operation)
        {
            case "listPromotions":
                app.MapGet("/api/v1/promotions", async (HttpContext c, PromotionCatalogService s,
                    string? cursor, int? limit, CancellationToken ct) =>
                    Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct)))
                    .ForOperation(operation).WithMetadata(new PromotionOperation(operation));
                break;
            case "createPromotion":
                app.MapPost("/api/v1/promotions", async (HttpContext c, PromotionCatalogService s,
                    JsonElement body, CancellationToken ct) =>
                    Versioned(c, await s.CreateAsync(Actor(c), RequestContracts.Decode<PromotionInput>(body),
                        Key(c), ct))).ForOperation(operation).WithMetadata(new PromotionOperation(operation));
                break;
            case "updatePromotion":
                app.MapPut("/api/v1/promotions/{id:guid}", async (HttpContext c, PromotionCatalogService s,
                    Guid id, JsonElement body, CancellationToken ct) =>
                    Versioned(c, await s.UpdateAsync(Actor(c), id, RequestContracts.Decode<PromotionInput>(body),
                        c.Version(), ct))).ForOperation(operation).WithMetadata(new PromotionOperation(operation));
                break;
            case "checkCoupon":
                app.MapPost("/api/v1/coupons/check", async (HttpContext c, CouponCheckService s,
                    JsonElement body, CancellationToken ct) =>
                    Results.Ok(await s.CheckAsync(Actor(c), RequestContracts.Decode<CouponCheck>(body), ct)))
                    .ForOperation(operation).WithMetadata(new PromotionOperation(operation));
                break;
            case "getReferral":
                app.MapGet("/api/v1/referral", async (HttpContext c, ReferralReadService s, CancellationToken ct) =>
                    Results.Ok(await s.GetAsync(Actor(c), ct)))
                    .ForOperation(operation).WithMetadata(new PromotionOperation(operation));
                break;
            case "listIncentives":
                app.MapGet("/api/v1/incentives", async (HttpContext c, IncentiveReadService s,
                    string? cursor, int? limit, CancellationToken ct) =>
                    Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct)))
                    .ForOperation(operation).WithMetadata(new PromotionOperation(operation));
                break;
        }
    }

    internal static AuthenticatedActor Actor(HttpContext c)
    {
        if (!Guid.TryParse(c.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) || id == Guid.Empty ||
            !Guid.TryParse(c.User.FindFirstValue("sid"), out var session) || session == Guid.Empty)
            throw AppFault.Forbidden();
        return new(id, session, c.User.FindFirstValue(ClaimTypes.Role) ?? "",
            c.User.FindAll("permission").Select(x => x.Value).ToArray());
    }

    private static string Key(HttpContext c)
    {
        var values = c.Request.Headers["Idempotency-Key"];
        var key = values.ToString();
        if (values.Count != 1 || key.Length is < 16 or > 128 || key.Any(ch => ch is < '!' or > '~'))
            throw AppFault.Invalid("مفتاح منع تكرار الطلب غير صحيح");
        return key;
    }

    private static IResult Versioned(HttpContext c, Promotion promotion)
    {
        c.Response.Headers.ETag = $"\"{promotion.Version}\"";
        return Results.Ok(promotion);
    }
}
