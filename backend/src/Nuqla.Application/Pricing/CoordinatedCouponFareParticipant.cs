using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Pricing;

namespace Nuqla.Application.Pricing;

/// <summary>Caller owns a READ COMMITTED transaction. Gross quote and immutable coupon
/// binding are staged together in pricing -> promotions lock order. The company bears the
/// discount: the fare and the captain's commission are always those of the gross quote.</summary>
public sealed class CoordinatedCouponFareParticipant(PricingService pricing,
    PersistedCouponBookingParticipant coupons)
{
    public async Task<(FareQuote Quote, QuotedCoupon Binding)> StageIssueAsync(AuthenticatedActor actor,
        ResolvedFareContext context, string code, TimeSpan lifetime, TimeSpan maximumRouteAge, CancellationToken ct)
    {
        return await pricing.StageVerifiedIssueWithCouponAsync(actor, context, lifetime, maximumRouteAge,
            quote => coupons.BindForIssueAsync(actor, Facts(quote), code, ct), ct);
    }

    /// <summary>Applies a coupon to a quote issued without one, then books it, all in the
    /// caller's transaction. A discount other than the one shown to the rider is refused.</summary>
    public async Task<(FareQuote Quote, CouponConsumptionReceipt Redemption)> StageNewCouponBookingAsync(
        AuthenticatedActor actor, FareQuote quote, Guid bookingId, string code, long expectedDiscountMinor,
        ResolvedFareContext current, int passengers, TimeSpan maximumRouteAge, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(quote);
        await pricing.AcquireBookingLockAsync(ct);
        QuotedCoupon binding;
        try { binding = await coupons.BindForIssueAsync(actor, Facts(quote), code, ct); }
        catch (AppFault fault) when (fault.Code == "state_conflict") { throw Changed(); }
        if (binding.DiscountMinor != expectedDiscountMinor) throw Changed();
        return await StageBookingAsync(actor, quote.Id, bookingId, current, passengers, maximumRouteAge, ct);
    }
    private static AppFault Changed() => new(409, "coupon_unavailable", "القسيمة لم تعد صالحة لهذه الرحلة؛ تحقّق منها من جديد");

    public async Task<(FareQuote Quote, CouponConsumptionReceipt Redemption)> StageBookingAsync(AuthenticatedActor actor,
        Guid quoteId, Guid bookingId, ResolvedFareContext current, int passengers, TimeSpan maximumRouteAge,
        CancellationToken ct)
    {
        return await pricing.ConsumeVerifiedWithCouponAsync(actor, quoteId, bookingId, current,
            passengers, maximumRouteAge, ct);
    }

    // Application integration boundary, not a public HTTP operation.
    // Keeps the underlying pricing staging method internal.
    public async Task<(FareQuote Quote, CouponConsumptionReceipt Redemption)> StageAssignedBookingAsync(
        AuthenticatedActor actor, Guid quoteId, Guid bookingId, ResolvedFareContext current,
        int passengers, TimeSpan maximumRouteAge,
        Func<FareQuote, CancellationToken, Task> stageAssignment, CancellationToken ct)
    {
        var result = await pricing.StageVerifiedAssignmentAsync(actor, quoteId, bookingId, current,
            passengers, maximumRouteAge, true, stageAssignment, ct);
        return (result.Quote, result.Coupon!);
    }

    private static TrustedCouponQuote Facts(FareQuote quote) =>
        new(quote.Id, quote.RiderId, quote.AmountMinorUnits, quote.Currency, quote.ExpiresAt, quote.ZoneId);
}
