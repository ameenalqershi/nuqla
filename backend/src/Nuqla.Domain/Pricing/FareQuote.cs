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
        CommissionMinorUnits = commissionMinorUnits; IssuedAt = issuedAt; ExpiresAt = expiresAt;
    }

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

    /// <summary>Validates ownership and current authoritative booking context, not a client price.</summary>
    public bool CanBook(Guid riderId, Guid pickupId, Guid destinationId, Guid zoneId,
        Guid categoryId, int requestedSeats, int availableSeats, FareTariff currentTariff,
        DateTimeOffset now) =>
        riderId == RiderId && pickupId == PickupId && destinationId == DestinationId &&
        zoneId == ZoneId && categoryId == CategoryId &&
        requestedSeats > 0 && requestedSeats <= Seats && requestedSeats <= availableSeats &&
        currentTariff.Id == TariffId && currentTariff.Version == TariffVersion &&
        currentTariff.ZoneId == ZoneId && currentTariff.CategoryId == CategoryId &&
        currentTariff.IsEffectiveAt(now) && now >= IssuedAt && now < ExpiresAt;
}
