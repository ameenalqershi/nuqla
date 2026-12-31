namespace Nuqla.Domain.Pricing;

/// <summary>Immutable server-issued quote. Persistence must store it before returning its ID.</summary>
public sealed class FareQuote
{
    private FareQuote() { }
    internal FareQuote(Guid riderId, Guid pickupId, Guid destinationId, FareTariff tariff,
        int seats, long distanceMeters, int durationSeconds, long amountMinorUnits,
        long commissionMinorUnits, DateTimeOffset issuedAt, DateTimeOffset expiresAt)
    {
        Id = Guid.NewGuid(); RiderId = riderId; PickupId = pickupId; DestinationId = destinationId;
        TariffId = tariff.Id; ZoneId = tariff.ZoneId; CategoryId = tariff.CategoryId;
        TariffVersion = tariff.Version; Seats = seats; DistanceMeters = distanceMeters;
        DurationSeconds = durationSeconds; AmountMinorUnits = amountMinorUnits;
        CommissionMinorUnits = commissionMinorUnits; IssuedAt = FareTimestamp.Persisted(issuedAt); ExpiresAt = expiresAt;
        issuedExactly = issuedAt;
    }

    // The unrounded instant of a quote issued in this process: the stored one may lie
    // up to a microsecond before a route that was measured in time.
    private readonly DateTimeOffset? issuedExactly;

    public Guid Id { get; private set; }
    public Guid RiderId { get; private set; }
    public Guid PickupId { get; private set; }
    public Guid DestinationId { get; private set; }
    public Guid TariffId { get; private set; }
    public Guid ZoneId { get; private set; }
    public Guid CategoryId { get; private set; }
    public long TariffVersion { get; private set; }
    public int Seats { get; private set; }
    public long DistanceMeters { get; private set; }
    public int DurationSeconds { get; private set; }
    public string Currency => FareTariff.Currency;
    public long AmountMinorUnits { get; private set; }
    public long CommissionMinorUnits { get; private set; }
    public long CaptainShareMinorUnits => AmountMinorUnits - CommissionMinorUnits;
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public Guid? ConsumedBookingId { get; private set; }
    public DateTimeOffset? ConsumedAt { get; private set; }
    public FareRouteEvidence? RouteEvidence { get; private set; }

    public void BindRouteEvidence(FareRouteEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (RouteEvidence is not null || ConsumedBookingId.HasValue ||
            evidence.PickupZoneId != ZoneId || !evidence.HasSupportedZonePolicy ||
            evidence.CalculatedAt > (issuedExactly ?? IssuedAt) || evidence.HasSameEndpoints ||
            DistanceMeters <= 0 || DurationSeconds <= 0)
            throw new InvalidOperationException("Invalid or already bound fare evidence.");
        RouteEvidence = evidence.ForPersistence();
    }

    // Called only after revalidation in the same transaction as the booking.
    public void MarkConsumed(Guid bookingId, DateTimeOffset now)
    {
        if (bookingId == Guid.Empty) throw new ArgumentException("Booking identifier is required.", nameof(bookingId));
        if (ConsumedBookingId.HasValue || now < IssuedAt || now >= ExpiresAt)
            throw new InvalidOperationException("The quote cannot be consumed.");
        ConsumedBookingId = bookingId;
        ConsumedAt = FareTimestamp.Persisted(now);
    }

    /// <summary>Validates ownership and current authoritative booking context, not a client price.</summary>
    public bool CanBook(Guid riderId, Guid pickupId, Guid destinationId, Guid zoneId,
        Guid categoryId, int requestedSeats, int availableSeats, FareTariff currentTariff,
        DateTimeOffset now) =>
        !ConsumedBookingId.HasValue && riderId == RiderId && pickupId == PickupId && destinationId == DestinationId &&
        zoneId == ZoneId && categoryId == CategoryId &&
        requestedSeats > 0 && requestedSeats <= Seats && requestedSeats <= availableSeats &&
        currentTariff.Id == TariffId && currentTariff.Version == TariffVersion &&
        currentTariff.ZoneId == ZoneId && currentTariff.CategoryId == CategoryId &&
        currentTariff.IsEffectiveAt(now) && now >= IssuedAt && now < ExpiresAt;
}
