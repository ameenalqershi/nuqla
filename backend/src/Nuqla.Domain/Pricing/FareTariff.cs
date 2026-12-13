namespace Nuqla.Domain.Pricing;

/// <summary>Server-selected immutable tariff revision. All monetary rates are YER minor units.</summary>
public sealed class FareTariff
{
    public const string Currency = "YER";
    public Guid Id { get; }
    public Guid ZoneId { get; }
    public Guid CategoryId { get; }
    public long Version { get; }
    public long BaseFare { get; }
    public long PerKilometer { get; }
    public long PerMinute { get; }
    public long MinimumFare { get; }
    public long WaitingPerMinute { get; }
    public int PeakMultiplierBasisPoints { get; }
    public int CommissionBasisPoints { get; }
    public DateTimeOffset EffectiveFrom { get; }
    public bool Enabled { get; }

    public FareTariff(Guid id, Guid zoneId, Guid categoryId, long version,
        long baseFare, long perKilometer, long perMinute, long minimumFare,
        long waitingPerMinute, int peakMultiplierBasisPoints, int commissionBasisPoints,
        DateTimeOffset effectiveFrom, bool enabled)
    {
        if (id == Guid.Empty || zoneId == Guid.Empty || categoryId == Guid.Empty)
            throw new ArgumentException("Tariff, zone and category identifiers are required.");
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        ArgumentOutOfRangeException.ThrowIfNegative(baseFare);
        ArgumentOutOfRangeException.ThrowIfNegative(perKilometer);
        ArgumentOutOfRangeException.ThrowIfNegative(perMinute);
        ArgumentOutOfRangeException.ThrowIfNegative(minimumFare);
        ArgumentOutOfRangeException.ThrowIfNegative(waitingPerMinute);
        if (peakMultiplierBasisPoints is < 1 or > 100_000)
            throw new ArgumentOutOfRangeException(nameof(peakMultiplierBasisPoints));
        if (commissionBasisPoints is < 0 or > 10_000)
            throw new ArgumentOutOfRangeException(nameof(commissionBasisPoints));
        Id = id; ZoneId = zoneId; CategoryId = categoryId; Version = version;
        BaseFare = baseFare; PerKilometer = perKilometer; PerMinute = perMinute;
        MinimumFare = minimumFare; WaitingPerMinute = waitingPerMinute;
        PeakMultiplierBasisPoints = peakMultiplierBasisPoints;
        CommissionBasisPoints = commissionBasisPoints;
        EffectiveFrom = effectiveFrom.ToUniversalTime(); Enabled = enabled;
    }

    public bool IsEffectiveAt(DateTimeOffset now) => Enabled && now >= EffectiveFrom;
}
