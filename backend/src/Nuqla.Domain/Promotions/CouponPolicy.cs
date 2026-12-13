namespace Nuqla.Domain.Promotions;

public enum DiscountKind { Percentage, Fixed }
public enum PromotionEligibility { All, FirstTrip }
public enum DiscountRounding { Down, NearestTiesUp }

/// <summary>Commercial terms are supplied by the server, not seeded by the domain.</summary>
public sealed class PromotionTerms
{
    public PromotionTerms(Guid id, string code, string title, DateTimeOffset validFrom,
        DateTimeOffset validTo, bool enabled, DiscountKind kind, PromotionEligibility eligibility,
        int? basisPoints, long? fixedMinor, long? maximumMinor, int? totalQuota, int? perActorQuota)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(title) ||
            validTo <= validFrom || !Enum.IsDefined(kind) || !Enum.IsDefined(eligibility) ||
            maximumMinor is <= 0 || totalQuota is <= 0 || perActorQuota is <= 0 ||
            (kind == DiscountKind.Percentage && (basisPoints is null or <= 0 or > 10000 || fixedMinor.HasValue)) ||
            (kind == DiscountKind.Fixed && (fixedMinor is null or <= 0 || basisPoints.HasValue)))
            throw new ArgumentException("Invalid promotion terms");
        Id = id; Code = code.Trim(); Title = title.Trim(); ValidFrom = validFrom.ToUniversalTime();
        ValidTo = validTo.ToUniversalTime(); Enabled = enabled; Kind = kind; Eligibility = eligibility;
        BasisPoints = basisPoints; FixedMinor = fixedMinor; MaximumMinor = maximumMinor;
        TotalQuota = totalQuota; PerActorQuota = perActorQuota;
    }

    public Guid Id { get; }
    public string Code { get; }
    public string Title { get; }
    public DateTimeOffset ValidFrom { get; }
    public DateTimeOffset ValidTo { get; }
    public bool Enabled { get; }
    public DiscountKind Kind { get; }
    public PromotionEligibility Eligibility { get; }
    public int? BasisPoints { get; }
    public long? FixedMinor { get; }
    public long? MaximumMinor { get; }
    public int? TotalQuota { get; }
    public int? PerActorQuota { get; }
}

/// <summary>Trusted server snapshot. Quota counts must be rechecked atomically when redeeming.</summary>
public sealed record CouponContext(Guid ActorId, Guid QuoteId, Guid QuoteOwnerId,
    DateTimeOffset QuoteExpiresAt, long FareMinor, int CompletedTrips, int TotalRedemptions,
    int ActorRedemptions, bool AlreadyRedeemedForQuote);

public sealed record CouponDecision(bool Eligible, long? DiscountMinor, string? ReasonCode);

public static class CouponPolicy
{
    public static CouponDecision Evaluate(PromotionTerms terms, string code, CouponContext context,
        DateTimeOffset now, DiscountRounding rounding)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(context);
        if (!Enum.IsDefined(rounding) || context.ActorId == Guid.Empty || context.QuoteId == Guid.Empty ||
            context.QuoteOwnerId == Guid.Empty || context.FareMinor < 0 || context.CompletedTrips < 0 ||
            context.TotalRedemptions < 0 || context.ActorRedemptions < 0 ||
            context.ActorRedemptions > context.TotalRedemptions)
            throw new ArgumentException("Invalid trusted coupon context");
        if (context.ActorId != context.QuoteOwnerId) return Denied("resource_scope_denied");
        if (now >= context.QuoteExpiresAt) return Denied("quote_expired");
        if (!string.Equals(terms.Code, code?.Trim(), StringComparison.Ordinal)) return Denied("coupon_not_found");
        if (!terms.Enabled || now < terms.ValidFrom || now >= terms.ValidTo) return Denied("coupon_inactive");
        if (terms.Eligibility == PromotionEligibility.FirstTrip && context.CompletedTrips != 0)
            return Denied("coupon_ineligible");
        if (context.AlreadyRedeemedForQuote) return Denied("coupon_already_redeemed");
        if ((terms.TotalQuota is int total && context.TotalRedemptions >= total) ||
            (terms.PerActorQuota is int perActor && context.ActorRedemptions >= perActor))
            return Denied("coupon_quota_exhausted");

        // Int128 avoids overflowing even when the fare is long.MaxValue.
        // Rounding is explicit; the caller must supply approved commercial policy.
        Int128 discount = terms.Kind == DiscountKind.Fixed ? terms.FixedMinor!.Value :
            ((Int128)context.FareMinor * terms.BasisPoints!.Value +
             (rounding == DiscountRounding.NearestTiesUp ? 5000 : 0)) / 10000;
        if (terms.MaximumMinor is long maximum && discount > maximum) discount = maximum;
        if (discount > context.FareMinor) discount = context.FareMinor;
        return new CouponDecision(true, (long)discount, null);
    }

    private static CouponDecision Denied(string reason) => new(false, null, reason);
}
