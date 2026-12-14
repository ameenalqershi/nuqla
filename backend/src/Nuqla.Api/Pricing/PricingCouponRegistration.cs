using Nuqla.Api.Promotions;
using Nuqla.Application.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Promotions;

namespace Nuqla.Api.Pricing;

/// <summary>Opt-in integration of the pricing-owned quote facts and booking guard
/// with ENG-01 participants. No public routes, default trip facts or funding policy.</summary>
public static class PricingCouponRegistration
{
    public static IServiceCollection AddPricingCouponIntegration(this IServiceCollection services, DiscountRounding rounding)
    {
        if (!Enum.IsDefined(rounding)) throw new ArgumentOutOfRangeException(nameof(rounding));
        if (services.Count(d => d.ServiceType == typeof(IRiderCouponTripFactsSource)) != 1)
            throw new InvalidOperationException("Exactly one authoritative rider trip facts source is required.");
        if (services.Any(d => d.ServiceType == typeof(ICouponQuoteFactsSource) ||
            d.ServiceType == typeof(IPricingBookingCouponGuard) ||
            d.ServiceType == typeof(CouponFareFactsReader) ||
            d.ServiceType == typeof(CoordinatedCouponFareParticipant) ||
            d.ServiceType == typeof(PromotionRepository) ||
            d.ServiceType == typeof(ICouponCheckReader) ||
            d.ServiceType == typeof(ICouponBookingRepository) ||
            d.ServiceType == typeof(CouponCheckService) ||
            d.ServiceType == typeof(CouponBookingService) ||
            d.ServiceType == typeof(PersistedCouponBookingParticipant)) ||
            services.Count(d => d.ServiceType == typeof(ICouponQuoteBindingStore)) > 1)
            throw new InvalidOperationException("Coupon integration already configured or conflicting participant present.");
        services.AddScoped<CouponFareFactsReader>();
        services.AddScoped<ICouponQuoteFactsSource, CouponQuoteFactsAdapter>();
        services.AddCouponParticipants(rounding);
        services.AddScoped<IPricingBookingCouponGuard, PromotionBookingCouponGuard>();
        services.AddScoped<CoordinatedCouponFareParticipant>();
        return services;
    }
}
