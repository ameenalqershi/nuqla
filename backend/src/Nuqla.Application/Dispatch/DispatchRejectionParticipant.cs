using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Dispatch;

namespace Nuqla.Application.Dispatch;

/// <summary>Owner-only rejection in the caller's trip transaction. Does not
/// alter the trip, fleet duty, booking quote, or any competing offer. Rejection
/// does not require a GPS proof or new provider request. No production route.</summary>
public sealed class DispatchRejectionParticipant(IDispatchOfferStore offers,
    IDispatchAcceptanceFence fence, TimeProvider clock)
{
    public async Task StageRejectAsync(AuthenticatedActor actor, Guid tripId,
        Guid offerId, long expectedVersion, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "captain")
            throw AppFault.Forbidden();
        if (tripId == Guid.Empty || offerId == Guid.Empty || expectedVersion < 1)
            throw AppFault.Invalid("بيانات رفض العرض غير صالحة");
        _ = await offers.LoadOwnedForUpdateAsync(tripId, actor.Id, offerId, ct)
            ?? throw AppFault.Missing();
        await fence.AcquireOffersAsync(tripId, [offerId], ct);
        var offer = await offers.LoadOwnedForUpdateAsync(tripId, actor.Id, offerId, ct)
            ?? throw AppFault.Missing();
        // Preserve the same fleet -> identity lock order as acceptance; no duty change.
        await fence.AcquireFleetAsync(ct);
        var expires = await fence.LockLiveCaptainAsync(actor, ct);
        var now = clock.GetUtcNow();
        if (now >= expires)
            throw new AppFault(401, "invalid_or_expired_token", "انتهت الجلسة؛ سجّل الدخول مجددًا");
        if (offer.Version != expectedVersion) throw AppFault.Version();
        if (!offer.IsAvailableTo(actor.Id, now))
            throw new AppFault(409, "state_conflict", "لم يعد العرض متاحًا للرفض");
        offer.Reject(actor.Id, expectedVersion, now);
    }
}
