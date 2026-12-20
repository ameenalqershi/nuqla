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

    /// <summary>The captain's own completion. Metered evidence when the meter can be
    /// sealed; the booked estimate when the meter was invalidated; null (refuse) when
    /// the captain is not verified at the destination or the trip does not match.
    /// An authority without a fallback offers only metered evidence.</summary>
    async Task<TripCompletionEvidence?> ReadCompletionAsync(AuthenticatedActor actor,
        Guid tripId, long tripVersion, Guid vehicleId, CancellationToken ct) =>
        await ReadApprovedMeteredAsync(actor,tripId,tripVersion,vehicleId,ct) is { } metered
            ? TripCompletionEvidence.FromMeter(metered) : null;

    /// <summary>Control staff way out for a stuck trip: estimated evidence only when the
    /// trip's meter is invalidated or the captain's latest accepted fix is older than the
    /// policy allows; null (refuse) otherwise. The caller authorizes the staff member.</summary>
    Task<TripCompletionEvidence?> ReadStuckAsync(Guid tripId, long tripVersion, Guid captainId,
        CancellationToken ct) => Task.FromResult<TripCompletionEvidence?>(null);
}
