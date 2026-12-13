using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Domain.Pricing;

namespace Nuqla.IntegrationTests.Pricing;

// Only for isolated pricing fixtures which cannot create a promotion binding.
// Never register this as a production fallback.
internal sealed class TestNoCouponBookingGuard : IPricingBookingCouponGuard
{
    public Task<CouponConsumptionReceipt?> StageAsync(AuthenticatedActor actor, FareQuote quote,
        Guid bookingId, bool requireCoupon, CancellationToken ct)
    {
        if (requireCoupon) throw new InvalidOperationException("No coupons in this fixture.");
        return Task.FromResult<CouponConsumptionReceipt?>(null);
    }
}
