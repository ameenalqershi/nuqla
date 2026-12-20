using Nuqla.Application.Fleet;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Pricing;

/// <summary>Short independent read transaction for durable fleet review facts.
/// It releases the fleet lock before any pickup route provider call. Only captains whom
/// dispatch would ask are returned: a price must not promise a car that never gets the request.</summary>
public interface IFareCandidateDiscovery
{
    Task<FleetCandidatePage> ReadAsync(Guid categoryId,int passengers,GeoCoordinate pickup,int scanLimit,
        TimeSpan presenceLimit,CancellationToken ct);
}
