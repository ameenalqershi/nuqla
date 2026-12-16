using Nuqla.Application.Fleet;

namespace Nuqla.Application.Pricing;

/// <summary>Short independent read transaction for durable fleet review facts.
/// It releases the fleet lock before any pickup route provider call.</summary>
public interface IFareCandidateDiscovery
{
    Task<FleetCandidatePage> ReadAsync(Guid categoryId,int passengers,int scanLimit,
        TimeSpan presenceLimit,CancellationToken ct);
}
