using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Promotions;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Promotions;

namespace Nuqla.IntegrationTests.Promotions;

public sealed class IncentiveCompositionTests
{
    // Test-only ports. Production composition must provide actual trip and ledger authorities.
    private sealed class Trips : IIncentiveTripSource
    {
        public Task<IReadOnlyList<CompletedTripFact>> ReadCompletedAsync(Guid captainId,
            DateTimeOffset startsAt, DateTimeOffset expiresAt, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CompletedTripFact>>([]);
    }

    private sealed class Ledger : IIncentiveLedger
    {
        public Task<Guid> StageCreditAsync(Guid campaignId, Guid captainId, long amountMinor,
            string currency, CancellationToken ct) => throw new InvalidOperationException("Resolution test only");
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
    public void ReadCompositionDoesNotInventTripAuthorityOrRegisterLedger()
    {
        var services = Services();
        services.AddIncentiveProgress();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.Throws<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IncentiveReadService>());
        Assert.Null(scope.ServiceProvider.GetService<IIncentiveTripSource>());
        Assert.Null(scope.ServiceProvider.GetService<IIncentiveLedger>());
        Assert.Null(scope.ServiceProvider.GetService<IncentiveSettlementParticipant>());
    }

    [Fact]
    public void ProgressResolvesWithTripAuthorityButWithoutFinance()
    {
        var services = Services();
        services.AddScoped<IIncentiveTripSource, Trips>();
        services.AddIncentiveProgress();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true, ValidateScopes = true
        });
        using var scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IncentiveReadService>());
        Assert.Null(scope.ServiceProvider.GetService<IIncentiveLedger>());
        Assert.Null(scope.ServiceProvider.GetService<IncentiveSettlementParticipant>());
    }

    [Fact]
    public void BothParticipantsShareRepositoryWithinScopeAndRequireLedgerForSettlement()
    {
        var services = Services();
        services.AddScoped<IIncentiveTripSource, Trips>();
        services.AddIncentiveProgress();
        services.AddIncentiveSettlement();
        using (var withoutLedger = services.BuildServiceProvider())
        using (var scope = withoutLedger.CreateScope())
            Assert.Throws<InvalidOperationException>(() =>
                scope.ServiceProvider.GetRequiredService<IncentiveSettlementParticipant>());
        services.AddScoped<IIncentiveLedger, Ledger>();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true, ValidateScopes = true
        });
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var sp = first.ServiceProvider;
        Assert.Same(sp.GetRequiredService<IIncentiveReader>(),
            sp.GetRequiredService<IIncentiveSettlementRepository>());
        Assert.IsType<EngagementRepository>(sp.GetRequiredService<IIncentiveReader>());
        Assert.NotSame(sp.GetRequiredService<IIncentiveReader>(),
            second.ServiceProvider.GetRequiredService<IIncentiveReader>());
        Assert.NotNull(sp.GetRequiredService<IncentiveSettlementParticipant>());
    }
}
