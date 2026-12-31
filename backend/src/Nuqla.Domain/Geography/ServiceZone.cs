using Nuqla.Domain.Common;

namespace Nuqla.Domain.Geography;

/// <summary>A simple polygon in geographic coordinates. Edges are straight
/// in longitude/latitude (local service areas, not global geodesic polygons).</summary>
public sealed class ServiceZone
{
    public const int MaximumVertices = 512;
    private readonly IReadOnlyList<GeoCoordinate> polygon;

    public ServiceZone(Guid id, Guid cityId, string name, IEnumerable<GeoCoordinate> vertices,
        bool enabled, int priceMultiplierBasisPoints, long version = 1)
    {
        if (id == Guid.Empty || cityId == Guid.Empty) throw new ArgumentException("Zone and city identities are required.");
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200 || !StoredText.Fits(name))
            throw new ArgumentException("Invalid zone name.", nameof(name));
        if (priceMultiplierBasisPoints is < 1 or > 100_000)
            throw new ArgumentOutOfRangeException(nameof(priceMultiplierBasisPoints));
        if (version < 1) throw new ArgumentOutOfRangeException(nameof(version));
        ArgumentNullException.ThrowIfNull(vertices);
        var points = vertices.Take(MaximumVertices + 2).ToList();
        if (points.Count > 1 && points[0] == points[^1]) points.RemoveAt(points.Count - 1);
        Validate(points);
        polygon = points.AsReadOnly();
        Id = id;
        CityId = cityId;
        Name = name.Trim();
        Enabled = enabled;
        PriceMultiplierBasisPoints = priceMultiplierBasisPoints;
        Version = version;
    }

    public Guid Id { get; }
    public Guid CityId { get; }
    public string Name { get; }
    public IReadOnlyList<GeoCoordinate> Polygon => polygon;
    public bool Enabled { get; }
    public int PriceMultiplierBasisPoints { get; }
    public long Version { get; }

    public ServiceZone Revise(Guid cityId, string name, IEnumerable<GeoCoordinate> vertices,
        bool enabled, int priceMultiplierBasisPoints) =>
        new(Id, cityId, name, vertices, enabled, priceMultiplierBasisPoints, checked(Version + 1));

    /// <summary>Area centroid, or the first boundary point where a bent zone has its centroid outside.</summary>
    public GeoCoordinate Center
    {
        get
        {
            double area = 0, latitude = 0, longitude = 0;
            var origin = polygon[0];
            for (var i = 1; i < polygon.Count - 1; i++)
            {
                var part = Cross(origin, polygon[i], polygon[i + 1]);
                area += part;
                latitude += part * (origin.Latitude + polygon[i].Latitude + polygon[i + 1].Latitude) / 3;
                longitude += part * (origin.Longitude + polygon[i].Longitude + polygon[i + 1].Longitude) / 3;
            }
            var center = new GeoCoordinate(latitude / area, longitude / area);
            return Covers(center) ? center : origin;
        }
    }

    /// <summary>Whether the two areas share any point, whatever their states. A shared
    /// border counts, because a pickup on it would have two zones.</summary>
    public bool Overlaps(ServiceZone other)
    {
        ArgumentNullException.ThrowIfNull(other);
        for (var i = 0; i < polygon.Count; i++)
            for (var j = 0; j < other.polygon.Count; j++)
                if (Intersects(polygon[i], polygon[(i + 1) % polygon.Count], other.polygon[j], other.polygon[(j + 1) % other.polygon.Count])) return true;
        return Covers(other.polygon[0]) || other.Covers(polygon[0]);
    }

    public bool Contains(GeoCoordinate point) => Enabled && Covers(point);

    private bool Covers(GeoCoordinate point)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var a = polygon[j];
            var b = polygon[i];
            if (OnSegment(a, b, point)) return true;
            if ((a.Latitude > point.Latitude) != (b.Latitude > point.Latitude) &&
                point.Longitude < (b.Longitude - a.Longitude) * (point.Latitude - a.Latitude) /
                    (b.Latitude - a.Latitude) + a.Longitude)
                inside = !inside;
        }
        return inside;
    }

    private static void Validate(IReadOnlyList<GeoCoordinate> points)
    {
        if (points.Count is < 3 or > MaximumVertices || points.Distinct().Count() != points.Count)
            throw new ArgumentException("Invalid polygon vertex count or duplicate vertex.");
        // This representation deliberately does not silently reinterpret antimeridian-spanning polygons.
        if (points.Max(p => p.Longitude) - points.Min(p => p.Longitude) >= 180 ||
            points.Any(p => Math.Abs(p.Latitude) == 90))
            throw new ArgumentException("Unsupported global polygon.");
        var origin = points[0];
        var twiceArea = 0.0;
        for (var i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            var c = points[(i + 2) % points.Count];
            twiceArea += Cross(origin, a, b);
            if (Orientation(a, b, c) == 0 && (OnSegment(a, b, c) || OnSegment(b, c, a)))
                throw new ArgumentException("Polygon edges overlap.");
            for (var j = i + 1; j < points.Count; j++)
            {
                if (j == i + 1 || (i == 0 && j == points.Count - 1)) continue;
                if (Intersects(a, b, points[j], points[(j + 1) % points.Count]))
                    throw new ArgumentException("Polygon is self-intersecting.");
            }
        }
        if (Math.Abs(twiceArea) <= 1e-12) throw new ArgumentException("Polygon has no usable area.");
    }

    private static double Cross(GeoCoordinate a, GeoCoordinate b, GeoCoordinate c) =>
        (b.Longitude - a.Longitude) * (c.Latitude - a.Latitude) -
        (b.Latitude - a.Latitude) * (c.Longitude - a.Longitude);
    private static int Orientation(GeoCoordinate a, GeoCoordinate b, GeoCoordinate c)
    {
        var cross = Cross(a, b, c);
        return Math.Abs(cross) <= 1e-12 ? 0 : Math.Sign(cross);
    }
    private static bool OnSegment(GeoCoordinate a, GeoCoordinate b, GeoCoordinate p) =>
        Orientation(a, b, p) == 0 &&
        p.Longitude >= Math.Min(a.Longitude, b.Longitude) && p.Longitude <= Math.Max(a.Longitude, b.Longitude) &&
        p.Latitude >= Math.Min(a.Latitude, b.Latitude) && p.Latitude <= Math.Max(a.Latitude, b.Latitude);
    private static bool Intersects(GeoCoordinate a, GeoCoordinate b, GeoCoordinate c, GeoCoordinate d)
    {
        var o1 = Orientation(a, b, c);
        var o2 = Orientation(a, b, d);
        var o3 = Orientation(c, d, a);
        var o4 = Orientation(c, d, b);
        return (o1 * o2 < 0 && o3 * o4 < 0) || OnSegment(a, b, c) || OnSegment(a, b, d) ||
            OnSegment(c, d, a) || OnSegment(c, d, b);
    }
}
