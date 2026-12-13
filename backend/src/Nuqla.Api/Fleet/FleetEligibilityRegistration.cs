using Nuqla.Application.Fleet;

namespace Nuqla.Api.Fleet;

/// <summary>Opt-in internal fleet eligibility composition. CAP-01 must supply
/// the durable, scoped review evidence source first. No default approval,
/// public endpoint, production wiring or fallback evidence is installed.</summary>
public static class FleetEligibilityRegistration
{
    public static IServiceCollection AddVerifiedFleetEligibility(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        // Preflight all dependencies and owned registrations before changing DI.
        // A single scoped store/evidence source keeps the transaction context shared.
        foreach (var required in new[] { typeof(IFleetReviewEvidenceSource),
                     typeof(IFleetCatalogStore), typeof(IFleetDutyStore) })
        {
            var registrations = services.Where(d => d.ServiceType == required).ToArray();
            if (registrations.Length != 1 || registrations[0].IsKeyedService ||
                registrations[0].Lifetime != ServiceLifetime.Scoped)
                throw new InvalidOperationException($"Exactly one scoped {required.Name} is required.");
        }
        var clocks = services.Where(d => d.ServiceType == typeof(TimeProvider)).ToArray();
        if (clocks.Length != 1 || clocks[0].IsKeyedService)
            throw new InvalidOperationException("Exactly one TimeProvider is required.");
        foreach (var owned in new[] { typeof(IFleetApprovalAuthority), typeof(IFleetEligibilitySource),
                     typeof(ReviewedFleetApprovalAuthority), typeof(CatalogEligibilitySource),
                     typeof(FleetDispatchService) })
            if (services.Any(d => d.ServiceType == owned))
                throw new InvalidOperationException($"Fleet eligibility composition already contains {owned.Name}.");
        services.AddScoped<IFleetApprovalAuthority, ReviewedFleetApprovalAuthority>();
        services.AddScoped<IFleetEligibilitySource, CatalogEligibilitySource>();
        services.AddScoped<FleetDispatchService>();
        return services;
    }
}
