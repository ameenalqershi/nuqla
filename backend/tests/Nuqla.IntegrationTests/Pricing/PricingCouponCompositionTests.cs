using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Pricing;
using Nuqla.Application.Common;
using Nuqla.Application.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;

namespace Nuqla.IntegrationTests.Pricing;

public sealed class PricingCouponCompositionTests
{
    private sealed class Trips : IRiderCouponTripFactsSource
    {
        public Task<RiderCouponTripFacts> ReadAsync(Guid riderId, CancellationToken ct) =>
            throw new InvalidOperationException("Resolution-only test");
    }

    [Fact]
    public void ExplicitCompositionUsesOneScopedAuthorityAndDoesNotRegisterIncentiveLedger()
    {
        var services = new ServiceCollection();
        services.AddDbContext<NuqlaDbContext>(o =>
            NuqlaDbContext.Configure(o, "Host=localhost;Database=nuqla_test;Username=nuqla_test"));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IPricingRepository, PricingRepository>();
        services.AddScoped<PricingService>();
        Assert.Throws<InvalidOperationException>(() => services.AddPricingCouponIntegration(DiscountRounding.Down));
        services.AddScoped<IRiderCouponTripFactsSource, Trips>();
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddPricingCouponIntegration((DiscountRounding)999));
        services.AddPricingCouponIntegration(DiscountRounding.Down);
        Assert.Throws<InvalidOperationException>(() => services.AddPricingCouponIntegration(DiscountRounding.NearestTiesUp));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true, ValidateScopes = true
        });
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var sp = first.ServiceProvider;
        Assert.IsType<CouponQuoteFactsAdapter>(sp.GetRequiredService<ICouponQuoteFactsSource>());
        Assert.IsType<PromotionBookingCouponGuard>(sp.GetRequiredService<IPricingBookingCouponGuard>());
        Assert.Single(sp.GetServices<ICouponQuoteBindingStore>());
        Assert.Same(sp.GetRequiredService<ICouponCheckReader>(), sp.GetRequiredService<ICouponBookingRepository>());
        Assert.NotSame(sp.GetRequiredService<ICouponQuoteFactsSource>(), second.ServiceProvider.GetRequiredService<ICouponQuoteFactsSource>());
        Assert.NotNull(sp.GetRequiredService<CoordinatedCouponFareParticipant>());
        Assert.Null(sp.GetService<IIncentiveLedger>());
        Assert.Null(sp.GetService<IPricingZoneCommitGuard>());
        Assert.Null(sp.GetService<IPricingFleetCommitGuard>());
    }
}
