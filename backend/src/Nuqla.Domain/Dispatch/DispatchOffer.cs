using Nuqla.Domain.Geography;

namespace Nuqla.Domain.Dispatch;

public enum DispatchOfferState { Pending, Accepted, Rejected, Expired, Superseded }

/// <summary>
/// Immutable offer identity and eligibility snapshot. An offer is advisory, not
/// an assignment or a trusted MAP estimate. The transaction owner must re-read
/// the trip and offer, authorize the live actor, and stage CAP/MAP/TRP together.
/// All timestamps use PostgreSQL microsecond precision; no default TTL.
/// </summary>
public sealed class DispatchOffer
{
    private DispatchOffer() { }
    public Guid Id { get; private set; }
    public Guid TripId { get; private set; }
    public Guid RiderId { get; private set; }
    public Guid CaptainId { get; private set; }
    public Guid VehicleId { get; private set; }
    public Guid CategoryId { get; private set; }
    public long TripVersion { get; private set; }
    public long CategoryVersion { get; private set; }
    public long DutyVersion { get; private set; }
    public int Passengers { get; private set; }
    public double PickupLatitude { get; private set; }
    public double PickupLongitude { get; private set; }
    public GeoCoordinate Pickup => new(PickupLatitude, PickupLongitude);
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DispatchOfferState State { get; private set; }
    public long Version { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public long? AssignedTripVersion { get; private set; }
    public long? PickupDistanceMeters { get; private set; }
    public int? PickupEtaSeconds { get; private set; }
    public DateTimeOffset? PickupCalculatedAt { get; private set; }


    public DispatchOffer(Guid id, Guid tripId, Guid riderId, Guid captainId,
        Guid vehicleId, Guid categoryId, long tripVersion, long categoryVersion,
        long dutyVersion, int passengers, GeoCoordinate pickup,
        DateTimeOffset issuedAt, DateTimeOffset expiresAt)
    {
        if (new[] { id, tripId, riderId, captainId, vehicleId, categoryId }.Contains(Guid.Empty) ||
            riderId == captainId || tripVersion < 1 || categoryVersion < 1 ||
            dutyVersion < 1 || passengers < 1)
            throw new ArgumentException("Invalid offer identity or evidence.");
        issuedAt = Persisted(issuedAt);
        expiresAt = Persisted(expiresAt);
        if (expiresAt <= issuedAt)
            throw new ArgumentException("Offer expiry must follow issuance.");
        Id = id; TripId = tripId; RiderId = riderId; CaptainId = captainId;
        VehicleId = vehicleId; CategoryId = categoryId; TripVersion = tripVersion;
        CategoryVersion = categoryVersion; DutyVersion = dutyVersion; Passengers = passengers;
        PickupLatitude = pickup.Latitude; PickupLongitude = pickup.Longitude;
        IssuedAt = issuedAt; ExpiresAt = expiresAt; Version = 1;
        State = DispatchOfferState.Pending;
    }

    // Only the issuance participant may bind provider metrics, after the
    // actual location commit guard has validated the in-process evidence.
    public void BindPickupMetrics(long distanceMeters,int etaSeconds,DateTimeOffset calculatedAt)
    {
        calculatedAt=Persisted(calculatedAt);
        if(State!=DispatchOfferState.Pending || Version!=1 || PickupCalculatedAt is not null ||
            distanceMeters<=0 || etaSeconds<=0 || calculatedAt>IssuedAt)
            throw new InvalidOperationException("Verified immutable pickup metrics required.");
        PickupDistanceMeters=distanceMeters;PickupEtaSeconds=etaSeconds;PickupCalculatedAt=calculatedAt;
    }

    public bool IsAvailableTo(Guid captainId, DateTimeOffset now)
    {
        now = Persisted(now);
        return captainId == CaptainId && State == DispatchOfferState.Pending &&
            IssuedAt <= now && now < ExpiresAt;
    }

    public bool MatchesTrip(Guid tripId, Guid riderId, long tripVersion,
        Guid categoryId, int passengers, GeoCoordinate pickup) =>
        TripId == tripId && RiderId == riderId && TripVersion == tripVersion &&
        CategoryId == categoryId && Passengers == passengers && Pickup == pickup;

    /// <summary>Only after CAP, MAP and TRP stage the same assignment in the
    /// caller transaction. Recheck expiry using final authoritative clock.</summary>
    public void Accept(Guid captainId, long expectedVersion, long assignedTripVersion, DateTimeOffset now)
    {
        RequireCaptain(captainId, expectedVersion, now);
        if (assignedTripVersion <= TripVersion)
            throw new ArgumentException("Assignment must advance the trip revision.");
        Resolve(DispatchOfferState.Accepted, now, assignedTripVersion);
    }

    public void Reject(Guid captainId, long expectedVersion, DateTimeOffset now)
    {
        RequireCaptain(captainId, expectedVersion, now);
        Resolve(DispatchOfferState.Rejected, now, null);
    }

    public void Expire(long expectedVersion, DateTimeOffset now)
    {
        RequirePending(expectedVersion);
        if (Persisted(now) < ExpiresAt)
            throw new InvalidOperationException("Offer has not expired.");
        Resolve(DispatchOfferState.Expired, now, null);
    }

    /// <summary>Caller verifies actual trip cancellation/competing assignment.
    /// Never resurrect an offer by changing its captain, trip or deadline.</summary>
    public void Supersede(long expectedVersion, DateTimeOffset now)
    {
        RequirePending(expectedVersion);
        Resolve(Persisted(now) >= ExpiresAt ? DispatchOfferState.Expired :
            DispatchOfferState.Superseded, now, null);
    }

    private void RequireCaptain(Guid captainId, long expectedVersion, DateTimeOffset now)
    {
        RequirePending(expectedVersion);
        if (!IsAvailableTo(captainId, now))
            throw new InvalidOperationException("Offer is not available to this captain.");
    }

    private void RequirePending(long expectedVersion)
    {
        if (State != DispatchOfferState.Pending || Version != expectedVersion)
            throw new InvalidOperationException("Stale or resolved offer.");
    }

    private void Resolve(DispatchOfferState state, DateTimeOffset now, long? assignedTripVersion)
    {
        now = Persisted(now);
        if (now < IssuedAt) throw new InvalidOperationException("Resolution predates issuance.");
        var version = checked(Version + 1);
        State = state; ResolvedAt = now; AssignedTripVersion = assignedTripVersion;
        Version = version;
    }

    private static DateTimeOffset Persisted(DateTimeOffset value)
    {
        var ticks = value.UtcTicks;
        return new DateTimeOffset(ticks - ticks % 10, TimeSpan.Zero);
    }
}
