using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Promotions;

namespace Nuqla.Application.Promotions;

/// <summary>Construct from the server-issued fare before any promotion discount, not a client DTO.
/// ZoneId is the quote's pickup zone: its city decides which offers apply.</summary>
public sealed record TrustedCouponQuote(Guid QuoteId, Guid RiderId, long GrossFareMinor,
    string Currency, DateTimeOffset ExpiresAt, Guid ZoneId);

/// <summary>Immutable server binding; must be persisted with the fare quote, never accepted from the client.</summary>
public sealed record QuotedCoupon(Guid PromotionId, long PromotionVersion, string Code,
    Guid QuoteId, Guid RiderId, long GrossFareMinor, long DiscountMinor, DateTimeOffset ExpiresAt)
{
    public long NetFareMinor => checked(GrossFareMinor - DiscountMinor);
}

/// <summary>TripCityId is the city of the quote's pickup zone; null for an unknown zone.</summary>
public sealed record CouponBookingSnapshot(VersionedPromotion Promotion, CouponAccountFacts Account,
    bool QuoteAlreadyRedeemed, bool FirstTripAlreadyClaimed, Guid? TripCityId);

public sealed record CouponRedemption(Guid PromotionId, long PromotionVersion, Guid QuoteId,
    Guid RiderId, Guid BookingId, long GrossFareMinor, long DiscountMinor,
    bool ClaimsFirstTrip, DateTimeOffset RedeemedAt);

/// <summary>
/// Implementation must require the caller's active transaction, take promotions:catalog after
/// pricing:tariffs (never reverse), and read fresh facts under the lock. The same lock must cover
/// catalog updates, all coupon redemptions, and authoritative first-trip claim checks.
/// Persist unique quote and booking IDs; protect first-trip claims across promotions per rider.
/// StageRedemptionAsync must join that same transaction, never commit independently.
/// No concrete repository is registered until migrations and trip integration are coordinated.
/// </summary>
public interface ICouponBookingRepository
{
    Task<CouponBookingSnapshot?> LockAndReadAsync(Guid riderId, Guid quoteId, string code, Guid pickupZoneId, CancellationToken ct);
    Task StageRedemptionAsync(CouponRedemption redemption, CancellationToken ct);
}

/// <summary>Internal participant for pricing and trip services. The caller owns the transaction.
/// Does not issue fare quotes, create trips, choose financial funding or commit.</summary>
public sealed class CouponBookingService(ICouponBookingRepository repository, TimeProvider clock,
    DiscountRounding rounding)
{
    public async Task<QuotedCoupon> EvaluateForQuoteAsync(AuthenticatedActor actor, TrustedCouponQuote quote,
        string code, CancellationToken ct)
    {
        RequireQuote(actor, quote, code);
        quote = quote with { ExpiresAt = PromotionTimestamp.Persisted(quote.ExpiresAt) };
        var snapshot = await Read(actor, quote, code, ct);
        var now = clock.GetUtcNow();
        var amount = Evaluate(snapshot, actor, quote, code, now);
        var p = snapshot.Promotion;
        return new QuotedCoupon(p.Id, p.Version, p.Terms.Code, quote.QuoteId, actor.Id,
            quote.GrossFareMinor, amount, Earlier(quote.ExpiresAt, p.Terms.ValidTo));
    }

    public async Task<CouponRedemption> RedeemForBookingAsync(AuthenticatedActor actor,
        TrustedCouponQuote quote, Guid bookingId, QuotedCoupon quotedCoupon, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(quotedCoupon);
        RequireQuote(actor, quote, quotedCoupon.Code);
        quote = quote with { ExpiresAt = PromotionTimestamp.Persisted(quote.ExpiresAt) };
        if (bookingId == Guid.Empty) throw AppFault.Invalid("معرف الحجز غير صحيح");
        if (quotedCoupon.PromotionId == Guid.Empty || quotedCoupon.PromotionVersion < 1 ||
            quotedCoupon.QuoteId != quote.QuoteId || quotedCoupon.RiderId != actor.Id ||
            quotedCoupon.GrossFareMinor != quote.GrossFareMinor || quotedCoupon.DiscountMinor < 0 ||
            quotedCoupon.DiscountMinor > quote.GrossFareMinor || quotedCoupon.ExpiresAt > quote.ExpiresAt)
            throw Conflict();
        var snapshot = await Read(actor, quote, quotedCoupon.Code, ct);
        var now = clock.GetUtcNow();
        var promotion = snapshot.Promotion;
        if (now >= quotedCoupon.ExpiresAt || promotion.Id != quotedCoupon.PromotionId ||
            promotion.Version != quotedCoupon.PromotionVersion ||
            quotedCoupon.ExpiresAt != Earlier(quote.ExpiresAt, promotion.Terms.ValidTo))
            throw Conflict();
        var discount = Evaluate(snapshot, actor, quote, quotedCoupon.Code, now);
        if (discount != quotedCoupon.DiscountMinor) throw Conflict();
        var redemption = new CouponRedemption(promotion.Id, promotion.Version, quote.QuoteId, actor.Id,
            bookingId, quote.GrossFareMinor, discount, promotion.Terms.Eligibility == PromotionEligibility.FirstTrip,
            PromotionTimestamp.Persisted(now));
        await repository.StageRedemptionAsync(redemption, ct);
        return redemption;
    }

    private async Task<CouponBookingSnapshot> Read(AuthenticatedActor actor, TrustedCouponQuote quote,
        string code, CancellationToken ct)
    {
        var snapshot = await repository.LockAndReadAsync(actor.Id, quote.QuoteId, code.Trim(), quote.ZoneId, ct)
            ?? throw Conflict();
        if (snapshot.Account.ActorId != actor.Id) throw AppFault.Forbidden();
        CouponFactsGuard.RequireConsistentCounts(snapshot.Account);
        return snapshot;
    }

    private long Evaluate(CouponBookingSnapshot snapshot, AuthenticatedActor actor,
        TrustedCouponQuote quote, string code, DateTimeOffset now)
    {
        var p = snapshot.Promotion.Terms;
        var a = snapshot.Account;
        // A first-trip claim is also exclusive across campaigns, even before a trip completes.
        if (p.Eligibility == PromotionEligibility.FirstTrip && snapshot.FirstTripAlreadyClaimed)
            throw Conflict();
        var decision = CouponPolicy.Evaluate(p, code,
            new CouponContext(actor.Id, quote.QuoteId, quote.RiderId, quote.ExpiresAt,
                quote.GrossFareMinor, a.CompletedTrips, a.TotalRedemptions, a.ActorRedemptions,
                snapshot.QuoteAlreadyRedeemed, snapshot.TripCityId), now, rounding);
        if (!decision.Eligible || decision.DiscountMinor is not long amount) throw Conflict();
        return amount;
    }

    private static void RequireQuote(AuthenticatedActor actor, TrustedCouponQuote quote, string code)
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (actor.Role != "rider" || actor.Id == Guid.Empty || quote.RiderId != actor.Id)
            throw AppFault.Forbidden();
        if (quote.QuoteId == Guid.Empty || quote.ZoneId == Guid.Empty || quote.GrossFareMinor < 0 || quote.Currency != "YER" ||
            string.IsNullOrWhiteSpace(code) || code.Trim().Length > 128)
            throw AppFault.Invalid("بيانات عرض السعر أو القسيمة غير صحيحة");
    }

    private static DateTimeOffset Earlier(DateTimeOffset first, DateTimeOffset second) => first <= second ? first : second;
    private static AppFault Conflict() => new(409, "state_conflict", "القسيمة أو عرض السعر لم يعد صالحًا");
}
