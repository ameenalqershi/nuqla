using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Promotions;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Promotions;

namespace Nuqla.IntegrationTests.Promotions;

public sealed class CouponCompositionTests
{
    // Resolution-only test ports; never activated as production sources.
    private sealed class Trips : IRiderCouponTripFactsSource
    {
        public Task<RiderCouponTripFacts> ReadAsync(Guid riderId, CancellationToken ct) =>
            throw new InvalidOperationException("Resolution test only");
    }

    private sealed class Quotes : ICouponQuoteFactsSource
    {
        public Task<CouponQuoteFacts?> ReadOwnedAsync(Guid riderId, Guid quoteId, CancellationToken ct) =>
            throw new InvalidOperationException("Resolution test only");
    }

    private static ServiceCollection Services()
    {
        var services = new ServiceCollection();
        services.AddDbContext<NuqlaDbContext>(options =>
            NuqlaDbContext.Configure(options, "Host=localhost;Database=nuqla_test;Username=nuqla_test"));
        services.AddSingleton(TimeProvider.System);
        return services;
    }

    [Fact]
    public void BindingOnlyCompositionDoesNotInventAuthoritiesOrEnableRedemption()
    {
        var services = Services();
        services.AddCouponBindingStore();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true, ValidateScopes = true
        });
        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;
        Assert.IsType<CouponQuoteBindingStore>(sp.GetRequiredService<ICouponQuoteBindingStore>());
        Assert.Null(sp.GetService<IRiderCouponTripFactsSource>());
        Assert.Null(sp.GetService<ICouponQuoteFactsSource>());
        Assert.Null(sp.GetService<PersistedCouponBookingParticipant>());
    }

    [Fact]
    public void CouponCompositionRequiresBothRealAuthoritiesAndExplicitRounding()
    {
        var services = Services();
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCouponParticipants((DiscountRounding)999));
        services.AddCouponParticipants(DiscountRounding.NearestTiesUp);
        using (var provider = services.BuildServiceProvider())
        using (var scope = provider.CreateScope())
            Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<CouponCheckService>());
        services.AddScoped<IRiderCouponTripFactsSource, Trips>();
        using (var provider = services.BuildServiceProvider())
        using (var scope = provider.CreateScope())
            Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<PersistedCouponBookingParticipant>());
    }

    [Fact]
    public void BothCouponPathsShareScopeAndBindingStoreIsStableWhenRegisteredFirst()
    {
        var services = Services();
        services.AddScoped<IRiderCouponTripFactsSource, Trips>();
        services.AddScoped<ICouponQuoteFactsSource, Quotes>();
        services.AddCouponBindingStore();
        services.AddCouponParticipants(DiscountRounding.Down);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true, ValidateScopes = true
        });
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var sp = first.ServiceProvider;
        Assert.Same(sp.GetRequiredService<ICouponCheckReader>(), sp.GetRequiredService<ICouponBookingRepository>());
        Assert.IsType<PromotionRepository>(sp.GetRequiredService<ICouponCheckReader>());
        Assert.Single(sp.GetServices<ICouponQuoteBindingStore>());
        Assert.NotSame(sp.GetRequiredService<ICouponQuoteBindingStore>(),
            second.ServiceProvider.GetRequiredService<ICouponQuoteBindingStore>());
        Assert.NotNull(sp.GetRequiredService<CouponCheckService>());
        Assert.NotNull(sp.GetRequiredService<PersistedCouponBookingParticipant>());
        Assert.Null(sp.GetService<IIncentiveLedger>());
    }
    [Fact]
    public void RepeatedCouponRegistrationCannotSilentlyChangeRoundingOrDescriptors()
    {
        var services = Services();
        services.AddScoped<IRiderCouponTripFactsSource, Trips>();
        services.AddScoped<ICouponQuoteFactsSource, Quotes>();
        services.AddCouponParticipants(DiscountRounding.Down);
        var original = services.ToArray();
        Assert.Throws<InvalidOperationException>(() => services.AddCouponParticipants(DiscountRounding.NearestTiesUp));
        Assert.Throws<InvalidOperationException>(() => services.AddCouponParticipants(DiscountRounding.Down));
        Assert.Equal(original, services.ToArray());
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true, ValidateScopes = true
        });
        using var scope = provider.CreateScope();
        Assert.Single(scope.ServiceProvider.GetServices<CouponCheckService>());
        Assert.Single(scope.ServiceProvider.GetServices<CouponBookingService>());
    }

    [Theory]
    [InlineData(typeof(PromotionRepository))]
    [InlineData(typeof(ICouponCheckReader))]
    [InlineData(typeof(ICouponBookingRepository))]
    [InlineData(typeof(CouponCheckService))]
    [InlineData(typeof(CouponBookingService))]
    [InlineData(typeof(PersistedCouponBookingParticipant))]
    public void ConflictingCoreRegistrationIsRejectedBeforeAnyDescriptorsAreAdded(Type serviceType)
    {
        var services = Services();
        services.AddScoped(serviceType, _ => throw new InvalidOperationException("Must not resolve conflicting registration."));
        var original = services.ToArray();
        Assert.Throws<InvalidOperationException>(() => services.AddCouponParticipants(DiscountRounding.Down));
        Assert.Equal(original, services.ToArray());
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(ICouponQuoteBindingStore));
    }
}
