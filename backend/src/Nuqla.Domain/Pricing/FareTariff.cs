namespace Nuqla.Domain.Pricing;

/// <summary>Server-selected immutable tariff revision. All monetary rates are YER minor units.</summary>
public sealed class FareTariff
{
    private FareTariff() { }
    public const string Currency = "YER";
    public Guid Id { get; private set; }
    public Guid ZoneId { get; private set; }
    public Guid CategoryId { get; private set; }
    public long Version { get; private set; }
    public long BaseFare { get; private set; }
    public long PerKilometer { get; private set; }
    public long PerMinute { get; private set; }
    public long MinimumFare { get; private set; }
    public long WaitingPerMinute { get; private set; }
    public int PeakMultiplierBasisPoints { get; private set; }
    public int CommissionBasisPoints { get; private set; }
    public DateTimeOffset EffectiveFrom { get; private set; }
    public bool Enabled { get; private set; }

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
        EffectiveFrom = FareTimestamp.PersistedStart(effectiveFrom); Enabled = enabled;
        effectiveExactly = effectiveFrom;
    }

    // The instant asked for, known until the tariff is read back; the stored one is never earlier.
    private readonly DateTimeOffset? effectiveExactly;

    public bool IsEffectiveAt(DateTimeOffset now) => Enabled && now >= (effectiveExactly ?? EffectiveFrom);
}
