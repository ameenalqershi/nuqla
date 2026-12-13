using System.Numerics;

namespace Nuqla.Domain.Pricing;

/// <summary>Exact rational arithmetic; round once to the nearest minor unit, ties upward.
/// No tariff selection, route measurement, peak schedule or promotional policy is inferred here.
/// All inputs except the rider's requested context must originate from trusted server services.</summary>
public static class FareCalculator
{
    private const int BasisPoints = 10_000;
    private const int RateDenominator = 60_000; // LCM(1000 meters, 60 seconds).

    public static FareQuote Issue(Guid riderId, Guid pickupId, Guid destinationId, Guid zoneId,
        Guid categoryId, int seats, long distanceMeters, int durationSeconds,
        bool peakApplies, FareTariff tariff, DateTimeOffset now, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(tariff);
        if (riderId == Guid.Empty || pickupId == Guid.Empty || destinationId == Guid.Empty)
            throw new ArgumentException("Rider and route identifiers are required.");
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seats);
        ArgumentOutOfRangeException.ThrowIfNegative(distanceMeters);
        ArgumentOutOfRangeException.ThrowIfNegative(durationSeconds);
        if (lifetime <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(lifetime));
        now = now.ToUniversalTime();
        if (!tariff.IsEffectiveAt(now) || tariff.ZoneId != zoneId || tariff.CategoryId != categoryId)
            throw new InvalidOperationException("No effective tariff for the requested zone and category.");

        var unrounded = (BigInteger)tariff.BaseFare * RateDenominator
            + (BigInteger)tariff.PerKilometer * distanceMeters * 60
            + (BigInteger)tariff.PerMinute * durationSeconds * 1000;
        var multiplier = peakApplies ? tariff.PeakMultiplierBasisPoints : BasisPoints;
        var fare = Math.Max(tariff.MinimumFare,
            RoundMinorUnits(unrounded * multiplier, RateDenominator * BasisPoints));
        var commission = RoundMinorUnits((BigInteger)fare * tariff.CommissionBasisPoints, BasisPoints);
        var issuedAt = FareTimestamp.Persisted(now);
        var expiresAt = FareTimestamp.Persisted(now.Add(lifetime));
        if (expiresAt <= issuedAt)
            throw new ArgumentOutOfRangeException(nameof(lifetime), "Quote lifetime is below storage precision.");
        return new FareQuote(riderId, pickupId, destinationId, tariff, seats, distanceMeters,
            durationSeconds, fare, commission, issuedAt, expiresAt);
    }

    public static long WaitingCharge(FareTariff tariff, int chargeableSeconds)
    {
        ArgumentNullException.ThrowIfNull(tariff);
        ArgumentOutOfRangeException.ThrowIfNegative(chargeableSeconds);
        return RoundMinorUnits((BigInteger)tariff.WaitingPerMinute * chargeableSeconds, 60);
    }

    private static long RoundMinorUnits(BigInteger numerator, int denominator)
    {
        var whole = BigInteger.DivRem(numerator, denominator, out var remainder);
        if (remainder * 2 >= denominator)
            whole++;
        // Fail rather than wrap a monetary amount that cannot fit the wire contract.
        return checked((long)whole);
    }
}
