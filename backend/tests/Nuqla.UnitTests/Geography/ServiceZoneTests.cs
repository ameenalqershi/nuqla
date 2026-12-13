using Nuqla.Domain.Geography;

namespace Nuqla.UnitTests.Geography;

public class ServiceZoneTests
{
    private static GeoCoordinate P(double x, double y) => new(15 + y, 44 + x);
    private static ServiceZone Zone(GeoCoordinate[] points, bool enabled = true) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Sanaa test zone", points, enabled, 10000);
    private static GeoCoordinate[] Square => [P(0,0), P(1,0), P(1,1), P(0,1)];

    [Fact]
    public void Polygon_is_closed_implicitly_and_can_be_concave()
    {
        var points = new[] {P(0,0), P(1,0), P(1,1), P(.5,.5), P(0,1), P(0,0)};
        var zone = Zone(points);
        Assert.Equal(5, zone.Polygon.Count);
        Assert.True(zone.Contains(P(.2,.4)));
        Assert.False(zone.Contains(P(.5,.9)));
        Assert.True(zone.Contains(P(0,.5)));
        Assert.True(zone.Contains(P(1,1)));
        Assert.False(zone.Contains(P(1.1,.5)));
        Assert.True(Zone(points.Reverse().ToArray()).Contains(P(.2,.4)));
    }

    [Fact]
    public void Polygon_is_immutable_and_revisions_keep_identity()
    {
        var points = Square;
        var zone = Zone(points);
        points[0] = P(2,2);
        Assert.True(zone.Contains(P(.1,.1)));
        var changed = zone.Revise(zone.CityId, "Revised", Square, false, 12500);
        Assert.Equal(zone.Id, changed.Id);
        Assert.Equal(2, changed.Version);
        Assert.Equal(12500, changed.PriceMultiplierBasisPoints);
        Assert.False(changed.Contains(P(.5,.5)));
        Assert.True(zone.Contains(P(.5,.5)));
    }

    [Fact]
    public void Self_intersections_duplicates_overlaps_and_degenerate_polygons_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => Zone([P(0,0), P(1,1), P(0,1), P(1,0)]));
        Assert.Throws<ArgumentException>(() => Zone([P(0,0), P(1,0), P(1,1), P(1,0), P(0,1)]));
        Assert.Throws<ArgumentException>(() => Zone([P(0,0), P(1,0), P(.5,0), P(1,1), P(0,1)]));
        Assert.Throws<ArgumentException>(() => Zone([P(0,0), P(1,0), P(2,0)]));
        Assert.Throws<ArgumentException>(() => Zone([P(0,0), P(1,0)]));
        Assert.Throws<ArgumentException>(() => Zone([new(0,179), new(1,-179), new(1,179)]));
    }

    [Fact]
    public void Oversized_geometry_and_invalid_commercial_parameters_are_rejected()
    {
        var points = Enumerable.Range(0, 513).Select(i => P(Math.Cos(i * .01), Math.Sin(i * .01))).ToArray();
        Assert.Throws<ArgumentException>(() => Zone(points));
        Assert.Throws<ArgumentException>(() => new ServiceZone(Guid.NewGuid(), Guid.Empty, "test", Square, true, 10000));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ServiceZone(Guid.NewGuid(), Guid.NewGuid(), "test", Square, true, 0));
    }
}
