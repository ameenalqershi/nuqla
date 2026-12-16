using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Trips;
using Nuqla.Domain.Dispatch;

namespace Nuqla.Application.Dispatch;

/// <summary>Explicit internal issuance policy. No commercial default. The scan
/// bound is a technical guard, not a dispatch ranking or eligibility policy.</summary>
public sealed record DispatchIssuancePolicy(TimeSpan OfferLifetime, TimeSpan PresenceLimit, int ScanLimit)
{
    public void Validate()
    {
        if (OfferLifetime.Ticks < 10 || PresenceLimit <= TimeSpan.Zero ||
            ScanLimit is < 1 or > 100)
            throw AppFault.Invalid("سياسة إصدار العرض غير صالحة");
    }
}

/// <summary>Stages one advisory offer in a caller-owned transaction under the
/// trip lock. A trusted scheduler supplies a candidate from bounded discovery
/// and an original MAP estimate obtained outside the transaction. Revalidates
/// the exact booked revision, fleet candidate and location; no provider calls,
/// assignment, quote consumption, event publication or independent commit.
/// No public registration or default scheduler/policy.</summary>
public sealed class DispatchOfferIssuanceParticipant(IDispatchOfferStore offers,
    ITripDispatchParticipant trips, FleetDispatchService fleet,
    IPickupLocationCommitGuard pickupGuard, IDispatchAcceptanceFence fence,
    TimeProvider clock)
{
    public async Task<DispatchOffer> StageIssueAsync(Guid tripId, long expectedTripVersion,
        FleetCandidate preparedCandidate, PickupEstimate estimate, Guid? after,
        DispatchIssuancePolicy policy, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(preparedCandidate);
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(policy);
        policy.Validate();
        if (tripId == Guid.Empty || expectedTripVersion < 1 ||
            preparedCandidate.CaptainId == Guid.Empty || preparedCandidate.VehicleId == Guid.Empty ||
            preparedCandidate.DutyVersion < 1 || after == Guid.Empty)
            throw AppFault.Invalid("بيانات إصدار العرض غير صالحة");
        if (estimate.CaptainId != preparedCandidate.CaptainId) throw Conflict();

        // This fence verifies the caller's trip lock before any downstream read.
        var offerId = Guid.NewGuid();
        await fence.AcquireOffersAsync(tripId, [offerId], ct);
        var trip = await trips.ReadDispatchableAsync(tripId, ct);
        if (trip is null || trip.TripId != tripId || trip.Status != "searching" ||
            trip.RiderId == preparedCandidate.CaptainId) throw Conflict();
        if (trip.Version != expectedTripVersion || trip.CategoryVersion < 1)
            throw AppFault.Version();

        await fence.AcquireFleetAsync(ct);
        await fleet.RequireCurrentCategoryAsync(trip.CategoryId, trip.Passengers, trip.CategoryVersion, ct);
        // The short discovery scope has already ended. Under the existing fleet
        // lock use the actual bounded read, not the wrapper that opens a new tx.
        var candidates = await fleet.FindCandidatesAsync(trip.CategoryId, trip.Passengers,
            after, policy.ScanLimit, policy.PresenceLimit, ct);
        if (!candidates.Candidates.Contains(preparedCandidate)) throw Conflict();
        await fence.AcquireLocationAsync(preparedCandidate.CaptainId, ct);
        await pickupGuard.RequireCurrentAsync(estimate, trip.CanonicalPickup, ct);

        // Issuance is advisory; acceptance independently rechecks all
        // evidence and deadlines. No fleet reads after geography lock acquisition.
        var now = clock.GetUtcNow();
        DateTimeOffset expires;
        try { expires = now.Add(policy.OfferLifetime); }
        catch (ArgumentOutOfRangeException) { throw AppFault.Invalid("مدة العرض غير صالحة"); }
        var offer = new DispatchOffer(offerId, trip.TripId, trip.RiderId,
            preparedCandidate.CaptainId, preparedCandidate.VehicleId, trip.CategoryId,
            trip.Version, trip.CategoryVersion, preparedCandidate.DutyVersion,
            trip.Passengers, trip.CanonicalPickup, now, expires);
        offer.BindPickupMetrics(estimate.DistanceMeters,estimate.DurationSeconds,estimate.CalculatedAt);
        await offers.StageNewAsync(offer, ct);
        return offer;
    }

    private static AppFault Conflict() => new(409, "state_conflict", "لم يعد المرشح متاحًا للعرض");
}
