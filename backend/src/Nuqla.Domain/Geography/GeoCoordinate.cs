namespace Nuqla.Domain.Geography;

public readonly record struct GeoCoordinate
{
    public GeoCoordinate(double latitude, double longitude)
    {
        if (!double.IsFinite(latitude) || latitude is < -90 or > 90)
            throw new ArgumentOutOfRangeException(nameof(latitude));
        if (!double.IsFinite(longitude) || longitude is < -180 or > 180)
            throw new ArgumentOutOfRangeException(nameof(longitude));
        Latitude = latitude;
        Longitude = longitude;
    }

    public double Latitude { get; }
    public double Longitude { get; }

    // Mean-earth spherical distance, suitable for approximate service-zone checks,
    // not road routing or authoritative billing.
    public double DistanceMetersTo(GeoCoordinate other)
    {
        const double radians = Math.PI / 180;
        const double earthRadiusMeters = 6_371_008.8;
        var latDelta = (other.Latitude - Latitude) * radians;
        var lonDelta = Math.IEEERemainder(other.Longitude - Longitude, 360) * radians;
        var sinLat = Math.Sin(latDelta / 2);
        var sinLon = Math.Sin(lonDelta / 2);
        var a = sinLat * sinLat + Math.Cos(Latitude * radians) *
            Math.Cos(other.Latitude * radians) * sinLon * sinLon;
        return 2 * earthRadiusMeters * Math.Asin(Math.Sqrt(Math.Clamp(a, 0, 1)));
    }
}
