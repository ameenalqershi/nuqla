using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Pricing;
using Nuqla.Application.Common;
using Nuqla.Application.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;
using Nuqla.Infrastructure.Promotions;
using Nuqla.Api.Promotions;

namespace Nuqla.IntegrationTests.Pricing;

public sealed class PricingCouponCompositionTests
{
    private sealed class Trips : IRiderCouponTripFactsSource
    {
        public Task<RiderCouponTripFacts> ReadAsync(Guid riderId, CancellationToken ct) =>
            throw new InvalidOperationException("Resolution-only test");
    }

    [Theory]
    [InlineData(typeof(PromotionRepository))]
    [InlineData(typeof(ICouponCheckReader))]
    [InlineData(typeof(ICouponBookingRepository))]
    [InlineData(typeof(CouponCheckService))]
    [InlineData(typeof(CouponBookingService))]
    [InlineData(typeof(PersistedCouponBookingParticipant))]
    public void ConflictingEngRegistrationCannotLeavePartialPricingComposition(Type conflict)
    {
        IServiceCollection services = new ServiceCollection();
        services.AddScoped<IRiderCouponTripFactsSource, Trips>();
        services.Add(ServiceDescriptor.Scoped(conflict, _ => throw new InvalidOperationException("Not resolved")));
        var before = services.ToArray();
        Assert.Throws<InvalidOperationException>(() => services.AddPricingCouponIntegration(DiscountRounding.Down));
        Assert.Equal(before, services.ToArray());
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(CouponFareFactsReader));
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IPricingBookingCouponGuard));
    }

    [Fact]
    public void ExistingBindingOnlyRegistrationIsPreservedButAmbiguousBindingIsRejected()
    {
        IServiceCollection services = new ServiceCollection();
        services.AddScoped<IRiderCouponTripFactsSource, Trips>();
        services.AddCouponBindingStore();
        var existing = Assert.Single(services.Where(d => d.ServiceType == typeof(ICouponQuoteBindingStore)));
        services.AddPricingCouponIntegration(DiscountRounding.Down);
        Assert.Same(existing, Assert.Single(services.Where(d => d.ServiceType == typeof(ICouponQuoteBindingStore))));
        IServiceCollection ambiguous = new ServiceCollection();
        ambiguous.AddScoped<IRiderCouponTripFactsSource, Trips>();
        ambiguous.Add(existing);
        ambiguous.Add(existing);
        var before = ambiguous.ToArray();
        Assert.Throws<InvalidOperationException>(() => ambiguous.AddPricingCouponIntegration(DiscountRounding.Down));
        Assert.Equal(before, ambiguous.ToArray());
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
