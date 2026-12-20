using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Pricing;

namespace Nuqla.Application.Pricing;

/// <summary>Qualification adapter. The caller already holds pricing:tariffs; the
/// binding store acquires promotions:catalog in that same transaction. No fallback
/// if storage is unavailable, no client-supplied binding, no independent commit.</summary>
public sealed class PromotionBookingCouponGuard(ICouponQuoteBindingStore bindings,
    PersistedCouponBookingParticipant coupons) : IPricingBookingCouponGuard
{
    public async Task<CouponConsumptionReceipt?> StageAsync(AuthenticatedActor actor, FareQuote quote,
        Guid bookingId, bool requireCoupon, CancellationToken ct)
    {
        var binding = await bindings.ReadOwnedBindingAsync(actor.Id, quote.Id, ct);
        if (binding is null && !requireCoupon) return null;
        if (binding is null || !requireCoupon)
            throw new AppFault(409, "state_conflict", "يلزم استخدام مسار الحجز المطابق لارتباط القسيمة");
        var redemption = await coupons.RedeemForBookingAsync(actor,
            new TrustedCouponQuote(quote.Id, quote.RiderId, quote.AmountMinorUnits, quote.Currency, quote.ExpiresAt, quote.ZoneId),
            bookingId, ct);
        return new(redemption.QuoteId, redemption.RiderId, redemption.BookingId,
            redemption.GrossFareMinor, redemption.DiscountMinor);
    }
}
