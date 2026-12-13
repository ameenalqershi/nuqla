using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Contracts.V1;

namespace Nuqla.Api.Promotions;

/// <summary>Prepared handlers, not production registration. Activate each group only after
/// its real storage, sources, policy and operation-manifest qualification.</summary>
public static class PromotionEndpoints
{
    public static void MapPromotionCatalog(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/promotions", async (HttpContext c, PromotionCatalogService s,
            string? cursor, int? limit, CancellationToken ct) =>
            Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listPromotions");
        app.MapPost("/api/v1/promotions", async (HttpContext c, PromotionCatalogService s,
            JsonElement body, CancellationToken ct) =>
            Versioned(c, await s.CreateAsync(Actor(c), RequestContracts.Decode<PromotionInput>(body),
                Key(c), ct))).ForOperation("createPromotion");
        app.MapPut("/api/v1/promotions/{id:guid}", async (HttpContext c, PromotionCatalogService s,
            Guid id, JsonElement body, CancellationToken ct) =>
            Versioned(c, await s.UpdateAsync(Actor(c), id, RequestContracts.Decode<PromotionInput>(body),
                c.Version(), ct))).ForOperation("updatePromotion");
    }

    public static void MapCouponChecks(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/v1/coupons/check", async (HttpContext c, CouponCheckService s,
            JsonElement body, CancellationToken ct) =>
            Results.Ok(await s.CheckAsync(Actor(c), RequestContracts.Decode<CouponCheck>(body), ct)))
            .ForOperation("checkCoupon");

    public static void MapReferralReads(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/referral", async (HttpContext c, ReferralReadService s, CancellationToken ct) =>
            Results.Ok(await s.GetAsync(Actor(c), ct))).ForOperation("getReferral");

    public static void MapIncentiveReads(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/incentives", async (HttpContext c, IncentiveReadService s,
            string? cursor, int? limit, CancellationToken ct) =>
            Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listIncentives");

    private static AuthenticatedActor Actor(HttpContext c) => new(c.ActorId(),
        Guid.Parse(c.User.FindFirstValue("sid")!), c.User.FindFirstValue(ClaimTypes.Role)!,
        c.User.FindAll("permission").Select(x => x.Value).ToArray());

    private static string Key(HttpContext c)
    {
        var values = c.Request.Headers["Idempotency-Key"];
        var key = values.ToString();
        if (values.Count != 1 || key.Length is < 16 or > 128 || string.IsNullOrWhiteSpace(key))
            throw AppFault.Invalid("مفتاح منع تكرار الطلب غير صحيح");
        return key;
    }

    private static IResult Versioned(HttpContext c, Promotion promotion)
    {
        c.Response.Headers.ETag = $"\"{promotion.Version}\"";
        return Results.Ok(promotion);
    }
}
