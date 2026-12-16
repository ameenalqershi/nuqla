using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Pricing;

namespace Nuqla.Infrastructure.Pricing;

/// <summary>Initial plain-cash scope still consults actual persisted coupon
/// bindings under the promotions lock. No redemption or discount is assumed.</summary>
public sealed class PlainCashCouponGuard(ICouponQuoteBindingStore bindings):IPricingBookingCouponGuard
{
    public async Task<CouponConsumptionReceipt?> StageAsync(AuthenticatedActor actor,FareQuote quote,
        Guid bookingId,bool requireCoupon,CancellationToken ct)
    {
        if(actor.Id!=quote.RiderId || requireCoupon ||
            await bindings.ReadOwnedBindingAsync(actor.Id,quote.Id,ct) is not null)
            throw new AppFault(409,"state_conflict","الحجز النقدي لا يدعم عرضاً مرتبطاً بقسيمة");
        return null;
    }
}
