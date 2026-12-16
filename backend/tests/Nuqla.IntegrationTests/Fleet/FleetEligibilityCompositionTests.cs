using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Fleet;
using Nuqla.Application.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Fleet;

public sealed class FleetEligibilityCompositionTests
{
    private static ServiceCollection Services()
    {
        var services = new ServiceCollection();
        services.AddDbContext<NuqlaDbContext>(o => NuqlaDbContext.Configure(o,
            "Host=localhost;Database=nuqla_test;Username=nuqla_test"));
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddFleetCatalog();
        return services;
    }

    [Fact]
    public void MissingOrAmbiguousEvidenceFailsBeforeChangingCollection()
    {
        var services = Services();
        AssertUnchanged(services);
        services.AddSingleton<IFleetReviewEvidenceSource, NoReview>();
        AssertUnchanged(services);
        services.Remove(services.Last());
        services.AddScoped<IFleetReviewEvidenceSource, NoReview>();
        services.AddScoped<IFleetReviewEvidenceSource, NoReview>();
        AssertUnchanged(services);
    }

    [Fact]
    public async Task CompositionUsesScopedStoresAndFailsClosedWithoutReview()
    {
        var services = Services();
        services.AddScoped<IFleetReviewEvidenceSource, NoReview>();
        services.AddVerifiedFleetEligibility();
        AssertUnchanged(services);
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();
        var approval = first.ServiceProvider.GetRequiredService<IFleetApprovalAuthority>();
        Assert.IsType<ReviewedFleetApprovalAuthority>(approval);
        Assert.Same(approval, first.ServiceProvider.GetRequiredService<IFleetApprovalAuthority>());
        Assert.NotSame(approval, second.ServiceProvider.GetRequiredService<IFleetApprovalAuthority>());
        var eligibility = first.ServiceProvider.GetRequiredService<IFleetEligibilitySource>();
        Assert.IsType<CatalogEligibilitySource>(eligibility);
        Assert.Equal(new FleetEligibility(false, null), await eligibility.GetAsync(Guid.NewGuid(), default));
        var dispatch = first.ServiceProvider.GetRequiredService<FleetDispatchService>();
        Assert.NotSame(dispatch, second.ServiceProvider.GetRequiredService<FleetDispatchService>());
    }

    [Fact]
    public void PreexistingAuthorityCannotBeSilentlyOverridden()
    {
        var services = Services();
        services.AddScoped<IFleetReviewEvidenceSource, NoReview>();
        services.AddScoped<IFleetApprovalAuthority, ReviewedFleetApprovalAuthority>();
        AssertUnchanged(services);
    }

    [Fact]
    public void MaintenanceRejectsMissingCompositionAndInvalidScheduleAtomically()
    {
        var services = Services();
        var before = services.ToArray();
        var schedule = new FleetEligibilityReconciliationSchedule(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(30), 10);
        Assert.Throws<InvalidOperationException>(() => services.AddFleetEligibilityMaintenance(schedule));
        Assert.Equal(before, services.ToArray());
        Assert.Throws<ArgumentException>(() => services.AddFleetEligibilityMaintenance(schedule with { BatchSize = 101 }));
        Assert.Equal(before, services.ToArray());
    }

    [Fact]
    public void AutoResumeMaintenanceRejectsMissingCompositionAndInvalidPresenceAtomically()
    {
        var services = Services();
        var before = services.ToArray();
        var schedule = new FleetAutoResumeSchedule(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(30), 10, TimeSpan.FromMinutes(2));
        Assert.Throws<InvalidOperationException>(() => services.AddFleetAutoResumeMaintenance(schedule));
        Assert.Equal(before, services.ToArray());
        Assert.Throws<ArgumentException>(() => services.AddFleetAutoResumeMaintenance(schedule with { PresenceLimit = TimeSpan.Zero }));
        Assert.Equal(before, services.ToArray());
    }

    private static void AssertUnchanged(IServiceCollection services)
    {
        var before = services.ToArray();
        Assert.Throws<InvalidOperationException>(() => services.AddVerifiedFleetEligibility());
        Assert.Equal(before, services.ToArray());
    }

    public sealed class NoReview : IFleetReviewEvidenceSource
    {
        public Task<CaptainReviewEvidence?> CaptainAsync(Guid captainId, CancellationToken ct) =>
            Task.FromResult<CaptainReviewEvidence?>(null);
        public Task<VehicleReviewEvidence?> VehicleAsync(Guid captainId, Guid vehicleId, CancellationToken ct) =>
            Task.FromResult<VehicleReviewEvidence?>(null);
    }
}
