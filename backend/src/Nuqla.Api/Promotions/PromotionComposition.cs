using Nuqla.Api.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Promotions;

namespace Nuqla.Api.Promotions;

/// <summary>Offers, coupons, invitations and the weekly goal. The company bears every
/// discount and reward: both are deducted from the captain's weekly commission.</summary>
public static class PromotionComposition
{
    /// <summary>Call before AddCashTripBooking, which then accepts coupons.</summary>
    public static void AddPromotions(this IServiceCollection services, IConfiguration section)
    {
        var perRider = section.GetValue<int?>("MaximumUsesPerRider") ?? 0;
        if (perRider is < 1 or > 1000) throw new InvalidOperationException("Promotions:MaximumUsesPerRider must be 1 to 1000.");
        var total = section["MaximumUses"] is { Length: > 0 } ? section.GetValue<int>("MaximumUses") : (int?)null;
        services.AddPromotionCatalog(new PromotionQuotaPolicy(total, perRider));
        services.AddScoped<IRiderCouponTripFactsSource, RiderCouponTripFactsSource>();
        services.AddPricingCouponIntegration(DiscountRounding.Down);
        ReferralSharePolicy share;
        try { share = new(section["InviteUrl"] ?? ""); }
        catch (ArgumentException e) { throw new InvalidOperationException("Promotions:InviteUrl must be https://<domain>/invite/.", e); }
        services.AddSingleton(share);
        services.AddSingleton(InvitePage.Create(section["AndroidAppUrl"], section["AppleAppUrl"]));
        services.AddScoped(s => new ReferralProfileStore(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<IReferralProfileStore>(s => s.GetRequiredService<ReferralProfileStore>());
        services.AddScoped<IReferralIdentitySource>(s => new ReferralIdentitySource(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<ReferralProvisioningParticipant>();
        services.AddScoped<IReferralReader, RiderInvitationReader>();
        services.AddScoped<ReferralReadService>();
        services.AddScoped<IIncentiveReader, WeeklyGoalReader>();
        services.AddScoped<IncentiveReadService>();
    }

    public static void MapPromotions(this IEndpointRouteBuilder app)
    {
        app.MapPromotionOperations("listPromotions", "createPromotion", "updatePromotion", "checkCoupon", "getReferral", "listIncentives");
        // The code is not looked up: the page is the same for everyone and reveals nothing.
        app.MapGet("/invite/{code}", (HttpContext c, InvitePage page) => page.Write(c)).AllowAnonymous().ExcludeFromDescription();
    }
}
