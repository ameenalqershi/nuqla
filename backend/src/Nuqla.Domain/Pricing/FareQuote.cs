namespace Nuqla.Domain.Pricing;

/// <summary>Immutable server-issued quote. Persistence must store it before returning its ID.</summary>
public sealed class FareQuote
{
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

    public Guid Id { get; }
    public Guid RiderId { get; }
    public Guid PickupId { get; }
    public Guid DestinationId { get; }
    public Guid TariffId { get; }
    public Guid ZoneId { get; }
    public Guid CategoryId { get; }
    public long TariffVersion { get; }
    public int Seats { get; }
    public long DistanceMeters { get; }
    public int DurationSeconds { get; }
    public string Currency => FareTariff.Currency;
    public long AmountMinorUnits { get; }
    public long CommissionMinorUnits { get; }
    public long CaptainShareMinorUnits => AmountMinorUnits - CommissionMinorUnits;
    public DateTimeOffset IssuedAt { get; }
    public DateTimeOffset ExpiresAt { get; }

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
