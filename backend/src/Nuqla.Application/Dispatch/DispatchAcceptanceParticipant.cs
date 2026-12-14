using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Domain.Dispatch;

namespace Nuqla.Application.Dispatch;

/// <summary>Transaction-only locks. No new transaction and no provider I/O.
/// The caller already holds the trip resource lock; offer keys are sorted.</summary>
public interface IDispatchAcceptanceFence
{
    Task AcquireOffersAsync(Guid tripId, IReadOnlyList<Guid> offerIds, CancellationToken ct);
    Task AcquireFleetAsync(CancellationToken ct);
    Task<DateTimeOffset> LockLiveCaptainAsync(AuthenticatedActor actor, CancellationToken ct);
    Task AcquireLocationAsync(Guid captainId, CancellationToken ct);
}

public sealed record DispatchAcceptance(Guid TripId, Guid OfferId, Guid CaptainId,
    long TripVersion, long OfferVersion, DateTimeOffset AcceptedAt);

/// <summary>Stages the single assignment in the caller's READ COMMITTED
/// transaction. The caller must authorize the live session, obtain the original
/// provider estimate outside the transaction after candidate eligibility, and
/// own idempotency, SaveChanges and commit/rollback. Never reconstruct MAP
/// evidence from the offer, and never consume the booking quote again.
/// No production registration.</summary>
public sealed class DispatchAcceptanceParticipant(IDispatchOfferStore offers,
    ITripDispatchParticipant trips, FleetDispatchService fleet,
    IPickupLocationCommitGuard pickupGuard, IDispatchAcceptanceFence fence,
    TimeProvider clock)
{
    public async Task<DispatchAcceptance> StageAcceptAsync(AuthenticatedActor actor,
        Guid tripId, Guid offerId, long expectedOfferVersion, PickupEstimate estimate,
        TimeSpan presenceLimit, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "captain")
            throw AppFault.Forbidden();
        if (tripId == Guid.Empty || offerId == Guid.Empty || expectedOfferVersion < 1 ||
            presenceLimit <= TimeSpan.Zero)
            throw AppFault.Invalid("بيانات قبول العرض غير صالحة");
        ArgumentNullException.ThrowIfNull(estimate);
        if (estimate.CaptainId != actor.Id) throw Conflict();

        // The store verifies the caller already holds the authoritative trip lock.
        var offer = await offers.LoadOwnedForUpdateAsync(tripId, actor.Id, offerId, ct)
            ?? throw AppFault.Missing();
        var competing = await offers.LoadPendingCompetitorsAsync(tripId, offerId, ct);
        await fence.AcquireOffersAsync(tripId, competing.Select(x => x.Id)
            .Append(offerId).Distinct().Order().ToArray(), ct);
        // Re-read under the offer locks, before staging any mutations.
        offer = await offers.LoadOwnedForUpdateAsync(tripId, actor.Id, offerId, ct)
            ?? throw AppFault.Missing();
        competing = await offers.LoadPendingCompetitorsAsync(tripId, offerId, ct);
        if (offer.Version != expectedOfferVersion) throw AppFault.Version();
        if (!offer.IsAvailableTo(actor.Id, clock.GetUtcNow())) throw Conflict();

        var trip = await trips.ReadDispatchableAsync(tripId, ct);
        if (trip is null || trip.Status != "searching" ||
            !offer.MatchesTrip(trip.TripId, trip.RiderId, trip.Version,
                trip.CategoryId, trip.Passengers, trip.CanonicalPickup))
            throw Conflict();
        // A live category matching the offer is not enough: the rider booked
        // against a particular category revision. Never silently change terms.
        if (trip.CategoryVersion < 1 || offer.CategoryVersion != trip.CategoryVersion)
            throw AppFault.Version();

        await fence.AcquireFleetAsync(ct);
        var accessExpiresAt = await fence.LockLiveCaptainAsync(actor, ct);
        if (!offer.IsAvailableTo(actor.Id, clock.GetUtcNow())) throw Conflict();

        await fleet.StageAssignmentAsync(actor.Id, tripId, offer.CategoryId, offer.Passengers,
            new FleetAssignmentEvidence(offer.VehicleId, offer.CategoryVersion, offer.DutyVersion),
            presenceLimit, ct);
        await fence.AcquireLocationAsync(actor.Id, ct);
        await pickupGuard.RequireCurrentAsync(estimate, trip.CanonicalPickup, ct);

        var assignedAt = clock.GetUtcNow();
        if (assignedAt >= accessExpiresAt) throw ExpiredSession();
        if (!offer.IsAvailableTo(actor.Id, assignedAt)) throw Conflict();
        var assignedRevision = await trips.StageAssignmentAsync(tripId, trip.Version,
            actor.Id, offerId, assignedAt, ct);

        // A slow participant must not turn an expired offer into an assignment.
        var now = clock.GetUtcNow();
        if (now >= accessExpiresAt) throw ExpiredSession();
        if (!offer.IsAvailableTo(actor.Id, now) || assignedRevision <= trip.Version)
            throw Conflict();
        offer.Accept(actor.Id, expectedOfferVersion, assignedRevision, now);
        foreach (var pending in competing)
            pending.Supersede(pending.Version, now);
        return new(tripId, offerId, actor.Id, assignedRevision, offer.Version,
            offer.ResolvedAt!.Value);
    }

    private static AppFault Conflict() => new(409, "state_conflict", "لم يعد العرض متاحًا للإسناد");
    private static AppFault ExpiredSession() => new(401, "invalid_or_expired_token", "انتهت الجلسة؛ سجّل الدخول مجددًا");
}
