using Nuqla.Application.Identity;
using Nuqla.Domain.Trips;

namespace Nuqla.Application.Trips;

/// <summary>Read and fence durable accepted measurement evidence, exact trip
/// assignment/revision and an explicitly approved metered fare policy. Must
/// reject missing or incompatible policies, including waiting/coupon/adjustment
/// cases. Caller holds trip, tariff, fleet and live session locks. No external
/// I/O, independent commit, or client-supplied measurements/prices.</summary>
public interface ITripCompletionAuthority
{
    Task<MeteredCompletionEvidence?> ReadApprovedMeteredAsync(AuthenticatedActor actor,
        Guid tripId, long tripVersion, Guid vehicleId, CancellationToken ct);
}
