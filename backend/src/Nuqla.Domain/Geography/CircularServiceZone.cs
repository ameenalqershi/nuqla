namespace Nuqla.Domain.Geography;

public enum ZoneMembership { Inside, Outside, Uncertain }

/// <summary>Approximate circular service area. A reported accuracy radius
/// overlapping its boundary is uncertain, not proof of eligibility.</summary>
public sealed class CircularServiceZone
{
    public CircularServiceZone(Guid id, GeoCoordinate center, double radiusMeters)
    {
        if (id == Guid.Empty) throw new ArgumentException("Zone identity is required.", nameof(id));
        if (!double.IsFinite(radiusMeters) || radiusMeters <= 0 || radiusMeters >= Math.PI * 6_371_008.8)
            throw new ArgumentOutOfRangeException(nameof(radiusMeters));
        Id = id;
        Center = center;
        RadiusMeters = radiusMeters;
    }

    public Guid Id { get; }
    public GeoCoordinate Center { get; }
    public double RadiusMeters { get; }

    public ZoneMembership Classify(LocationObservation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        var distance = Center.DistanceMetersTo(location.Point);
        if (distance + location.AccuracyMeters <= RadiusMeters) return ZoneMembership.Inside;
        if (distance - location.AccuracyMeters > RadiusMeters) return ZoneMembership.Outside;
        return ZoneMembership.Uncertain;
    }
}
