using Nuqla.Application.Identity;
using Nuqla.Domain.Pricing;

namespace Nuqla.Application.Pricing;

public sealed record CouponConsumptionReceipt(Guid QuoteId, Guid RiderId, Guid BookingId,
    long GrossFareMinor, long DiscountMinor);

/// <summary>Mandatory booking participant. Called only after the pricing tariff lock in
/// the caller-owned READ COMMITTED transaction. Implementations must consult durable,
/// owner-scoped binding under the promotions lock, reject plain booking of bound quotes,
/// reject missing binding for coupon booking, and stage actual redemption if required.
/// No independent commit. Missing/unavailable authority must fail closed.
/// </summary>
public interface IPricingBookingCouponGuard
{
    Task<CouponConsumptionReceipt?> StageAsync(AuthenticatedActor actor, FareQuote quote,
        Guid bookingId, bool requireCoupon, CancellationToken ct);
}
