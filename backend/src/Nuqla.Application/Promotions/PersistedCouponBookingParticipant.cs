using Nuqla.Application.Common;
using Nuqla.Application.Identity;

namespace Nuqla.Application.Promotions;

/// <summary>Durable immutable server binding. Both methods require the caller's transaction
/// and the promotions catalog lock, acquired after pricing:tariffs. No independent commit.</summary>
public interface ICouponQuoteBindingStore
{
    Task<QuotedCoupon?> ReadOwnedBindingAsync(Guid riderId, Guid quoteId, CancellationToken ct);
    Task StageBindingAsync(QuotedCoupon binding, CancellationToken ct);
}

/// <summary>Opt-in coordinator for PRC/TRP. The issuer persists its own fare and this binding
/// atomically. Booking must load the binding from storage, not accept it from a request.
/// Coupon-bearing public fare quotes remain disabled pending approved funding and actual booking integration.</summary>
public sealed class PersistedCouponBookingParticipant(CouponBookingService coupons, ICouponQuoteBindingStore bindings)
{
    public async Task<QuotedCoupon> BindForIssueAsync(AuthenticatedActor actor, TrustedCouponQuote quote,
        string code, CancellationToken ct)
    {
        // Calculate and validate under the caller's catalog lock; binding is not a redemption/reservation.
        var binding = await coupons.EvaluateForQuoteAsync(actor, quote, code, ct);
        await bindings.StageBindingAsync(binding, ct);
        return binding;
    }

    public async Task<CouponRedemption> RedeemForBookingAsync(AuthenticatedActor actor, TrustedCouponQuote quote,
        Guid bookingId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (actor.Role != "rider" || actor.Id == Guid.Empty || quote.RiderId != actor.Id)
            throw AppFault.Forbidden();
        if (quote.QuoteId == Guid.Empty || bookingId == Guid.Empty) throw AppFault.Invalid("بيانات الحجز غير صحيحة");
        var binding = await bindings.ReadOwnedBindingAsync(actor.Id, quote.QuoteId, ct) ??
            throw new AppFault(409, "state_conflict", "لا يوجد ارتباط محفوظ للقسيمة");
        return await coupons.RedeemForBookingAsync(actor, quote, bookingId, binding, ct);
    }
}
