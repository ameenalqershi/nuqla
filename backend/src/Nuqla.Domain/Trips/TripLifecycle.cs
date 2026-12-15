using Nuqla.Domain.Geography;
using Nuqla.Domain.Pricing;

namespace Nuqla.Domain.Trips;

public enum TripLifecycleStatus { Searching, Assigned, Arriving, Arrived, InProgress, Completed, Cancelled, NoShow }

/// <summary>Persistable trip aggregate. The caller must consume the owned quote
/// and stage this record in the same transaction. This is not booking authority:
/// payment, coupon, live actor, offer and fleet evidence must be verified by the
/// respective application participants. Quote amounts are estimates, not settlement.</summary>
public sealed class TripLifecycle
{
    private TripLifecycle() { }
    public Guid Id { get; private set; }
    public Guid RiderId { get; private set; }
    public Guid QuoteId { get; private set; }
    public Guid PaymentMethodId { get; private set; }
    public Guid PickupId { get; private set; }
    public Guid DestinationId { get; private set; }
    public double PickupLatitude { get; private set; }
    public double PickupLongitude { get; private set; }
    public double DestinationLatitude { get; private set; }
    public double DestinationLongitude { get; private set; }
    public Guid ZoneId { get; private set; }
    public Guid CategoryId { get; private set; }
    public long CategoryVersion { get; private set; }
    public int Passengers { get; private set; }
    public Guid TariffId { get; private set; }
    public long TariffVersion { get; private set; }
    public long QuotedFareMinor { get; private set; }
    public long QuotedCommissionMinor { get; private set; }
    public string Currency => FareTariff.Currency;
    public DateTimeOffset BookedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public TripLifecycleStatus Status { get; private set; }
    public long Version { get; private set; }
    public Guid? CaptainId { get; private set; }
    public Guid? OfferId { get; private set; }
    public DateTimeOffset? AssignedAt { get; private set; }
    public DateTimeOffset? ArrivedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }

    public GeoCoordinate PickupPoint => new(PickupLatitude, PickupLongitude);
    public GeoCoordinate DestinationPoint => new(DestinationLatitude, DestinationLongitude);

    public static TripLifecycle CreateSearching(Guid id, Guid riderId, Guid paymentMethodId, FareQuote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (id == Guid.Empty || riderId == Guid.Empty || paymentMethodId == Guid.Empty ||
            quote.Id == Guid.Empty || quote.RiderId != riderId || quote.ConsumedBookingId != id ||
            quote.ConsumedAt is not { } booked || booked < quote.IssuedAt || booked >= quote.ExpiresAt ||
            quote.RouteEvidence is not { } route || !route.HasSupportedZonePolicy ||
            route.PickupZoneId != quote.ZoneId || route.CalculatedAt > booked ||
            quote.PickupId == quote.DestinationId || quote.Seats < 1 || quote.DistanceMeters < 1 ||
            quote.DurationSeconds < 1 || quote.AmountMinorUnits < 0 ||
            quote.CommissionMinorUnits < 0 || quote.CommissionMinorUnits > quote.AmountMinorUnits)
            throw new InvalidOperationException("A consumed, verified, owned quote for this trip is required.");
        var pickup = new GeoCoordinate(route.PickupLatitude, route.PickupLongitude);
        var destination = new GeoCoordinate(route.DestinationLatitude, route.DestinationLongitude);
        if (pickup == destination) throw new InvalidOperationException("Distinct canonical endpoints are required.");
        return new TripLifecycle
        {
            Id = id, RiderId = riderId, QuoteId = quote.Id, PaymentMethodId = paymentMethodId,
            PickupId = quote.PickupId, DestinationId = quote.DestinationId,
            PickupLatitude = pickup.Latitude, PickupLongitude = pickup.Longitude,
            DestinationLatitude = destination.Latitude, DestinationLongitude = destination.Longitude,
            ZoneId = quote.ZoneId, CategoryId = quote.CategoryId, CategoryVersion = route.CategoryVersion,
            Passengers = quote.Seats, TariffId = quote.TariffId, TariffVersion = quote.TariffVersion,
            QuotedFareMinor = quote.AmountMinorUnits, QuotedCommissionMinor = quote.CommissionMinorUnits,
            BookedAt = Persisted(booked), UpdatedAt = Persisted(booked),
            Status = TripLifecycleStatus.Searching, Version = 1
        };
    }

    /// <summary>Only DSP's verified caller-owned transaction may stage this change.
    /// The domain checks the trip revision/state; persisted offer and fleet proofs
    /// are independent prerequisites, not implied by these identifiers.</summary>
    public void Assign(long expectedVersion, Guid captainId, Guid offerId, DateTimeOffset at)
    {
        if (Status != TripLifecycleStatus.Searching || CaptainId is not null ||
            captainId == Guid.Empty || captainId == RiderId || offerId == Guid.Empty)
            throw new InvalidOperationException("Trip is not dispatchable.");
        var (version, timestamp) = Next(expectedVersion, at);
        CaptainId = captainId; OfferId = offerId; AssignedAt = timestamp;
        Apply(TripLifecycleStatus.Assigned, version, timestamp);
    }

    public void MarkArriving(long expectedVersion, Guid captainId, DateTimeOffset at)
    {
        RequireCaptain(captainId);
        if (Status != TripLifecycleStatus.Assigned)
            throw new InvalidOperationException("Trip must be assigned.");
        var (version, timestamp) = Next(expectedVersion, at);
        Apply(TripLifecycleStatus.Arriving, version, timestamp);
    }

    public void MarkArrived(long expectedVersion, Guid captainId, DateTimeOffset at)
    {
        RequireCaptain(captainId);
        if (Status is not (TripLifecycleStatus.Assigned or TripLifecycleStatus.Arriving))
            throw new InvalidOperationException("Trip is not awaiting pickup.");
        var (version, timestamp) = Next(expectedVersion, at);
        ArrivedAt = timestamp;
        Apply(TripLifecycleStatus.Arrived, version, timestamp);
    }

    /// <summary>Caller must verify and consume the current start-code challenge
    /// in the same transaction. Domain transition alone is not authorization.</summary>
    public void MarkStarted(long expectedVersion, Guid captainId, DateTimeOffset at)
    {
        RequireCaptain(captainId);
        if (Status != TripLifecycleStatus.Arrived || ArrivedAt is null)
            throw new InvalidOperationException("Trip must be at pickup.");
        var (version, timestamp) = Next(expectedVersion, at);
        StartedAt = timestamp;
        Apply(TripLifecycleStatus.InProgress, version, timestamp);
    }

    private void RequireCaptain(Guid captainId)
    {
        if (captainId == Guid.Empty || CaptainId != captainId)
            throw new InvalidOperationException("Only the assigned captain can advance pickup.");
    }

    private (long Version, DateTimeOffset At) Next(long expectedVersion, DateTimeOffset at)
    {
        if (expectedVersion != Version) throw new InvalidOperationException("Stale trip version.");
        at = Persisted(at);
        if (at < UpdatedAt) throw new InvalidOperationException("Trip time cannot regress.");
        return (checked(Version + 1), at);
    }

    private void Apply(TripLifecycleStatus status, long version, DateTimeOffset at)
    {
        Status = status; Version = version; UpdatedAt = at;
    }

    private static DateTimeOffset Persisted(DateTimeOffset at)
    {
        var ticks = at.UtcTicks;
        return new DateTimeOffset(ticks - ticks % 10, TimeSpan.Zero);
    }
}
