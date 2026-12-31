namespace Nuqla.Domain.Pricing;

/// <summary>Server-verified route and catalog evidence, persisted with a quote.
/// </summary>
public sealed class FareRouteEvidence
{
    private FareRouteEvidence() { }
    public FareRouteEvidence(Guid pickupZoneId, long pickupZoneVersion, int pickupMultiplier,
        Guid destinationZoneId, long destinationZoneVersion, int destinationMultiplier,
        long categoryVersion, double pickupLatitude, double pickupLongitude,
        double destinationLatitude, double destinationLongitude, DateTimeOffset calculatedAt)
    {
        if (pickupZoneId == Guid.Empty || destinationZoneId == Guid.Empty ||
            pickupZoneVersion < 1 || destinationZoneVersion < 1 || categoryVersion < 1 ||
            pickupMultiplier is < 1 or > 100000 || destinationMultiplier is < 1 or > 100000 ||
            !ValidPoint(pickupLatitude, pickupLongitude) || !ValidPoint(destinationLatitude, destinationLongitude))
            throw new ArgumentException("Invalid authoritative fare evidence.");
        PickupZoneId = pickupZoneId; PickupZoneVersion = pickupZoneVersion; PickupMultiplier = pickupMultiplier;
        DestinationZoneId = destinationZoneId; DestinationZoneVersion = destinationZoneVersion;
        DestinationMultiplier = destinationMultiplier; CategoryVersion = categoryVersion;
        PickupLatitude = pickupLatitude; PickupLongitude = pickupLongitude;
        DestinationLatitude = destinationLatitude; DestinationLongitude = destinationLongitude;
        CalculatedAt = calculatedAt.ToUniversalTime();
    }

    public Guid PickupZoneId { get; private set; }
    public long PickupZoneVersion { get; private set; }
    public int PickupMultiplier { get; private set; }
    public Guid DestinationZoneId { get; private set; }
    public long DestinationZoneVersion { get; private set; }
    public int DestinationMultiplier { get; private set; }
    public long CategoryVersion { get; private set; }
    public double PickupLatitude { get; private set; }
    public double PickupLongitude { get; private set; }
    public double DestinationLatitude { get; private set; }
    public double DestinationLongitude { get; private set; }
    public DateTimeOffset CalculatedAt { get; private set; }

    internal FareRouteEvidence ForPersistence() => new(PickupZoneId, PickupZoneVersion, PickupMultiplier,
        DestinationZoneId, DestinationZoneVersion, DestinationMultiplier, CategoryVersion,
        PickupLatitude, PickupLongitude, DestinationLatitude, DestinationLongitude,
        FareTimestamp.Persisted(CalculatedAt));

    public bool IsFresh(DateTimeOffset now, TimeSpan maximumAge) =>
        maximumAge > TimeSpan.Zero && CalculatedAt <= now && now - CalculatedAt <= maximumAge;

    // Restrict the supported integration to same-zone, neutral multipliers until
    // cross-zone and multiplier stacking rules receive explicit product approval.
    public bool HasSupportedZonePolicy => PickupZoneId == DestinationZoneId &&
        PickupZoneVersion == DestinationZoneVersion && PickupMultiplier == 10000 && DestinationMultiplier == 10000;

    /// <summary>A route from a point to itself is no trip, whatever was measured.</summary>
    public bool HasSameEndpoints => PickupLatitude == DestinationLatitude && PickupLongitude == DestinationLongitude;

    public bool Matches(FareRouteEvidence current) =>
        PickupZoneId == current.PickupZoneId && PickupZoneVersion == current.PickupZoneVersion &&
        PickupMultiplier == current.PickupMultiplier &&
        DestinationZoneId == current.DestinationZoneId && DestinationZoneVersion == current.DestinationZoneVersion &&
        DestinationMultiplier == current.DestinationMultiplier && CategoryVersion == current.CategoryVersion &&
        PickupLatitude == current.PickupLatitude && PickupLongitude == current.PickupLongitude &&
        DestinationLatitude == current.DestinationLatitude && DestinationLongitude == current.DestinationLongitude;

    private static bool ValidPoint(double latitude, double longitude) =>
        double.IsFinite(latitude) && latitude is >= -90 and <= 90 &&
        double.IsFinite(longitude) && longitude is >= -180 and <= 180;
}
