using Nuqla.Domain.Dispatch;

namespace Nuqla.Application.Dispatch;

/// <summary>Caller holds the trip resource lock before any offer/fleet lock.
/// No independent commit. Read-only discovery is advisory, never assignment authority.</summary>
public interface IDispatchOfferStore
{
    Task StageNewAsync(DispatchOffer offer, CancellationToken ct);
    Task StageReplacementAsync(Guid previousId, DispatchOffer offer, DateTimeOffset now, CancellationToken ct);
    Task<DispatchOffer?> ReadOwnedAsync(Guid captainId, Guid offerId, CancellationToken ct);
    Task<DispatchOffer?> LoadOwnedForUpdateAsync(Guid tripId, Guid captainId, Guid offerId, CancellationToken ct);
    Task<IReadOnlyList<DispatchOffer>> LoadPendingCompetitorsAsync(Guid tripId, Guid acceptedOfferId, CancellationToken ct);
}
