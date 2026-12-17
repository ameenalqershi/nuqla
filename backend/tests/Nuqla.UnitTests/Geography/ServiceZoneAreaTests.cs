using Nuqla.Domain.Geography;

namespace Nuqla.UnitTests.Geography;

public sealed class ServiceZoneAreaTests
{
    private static ServiceZone Zone(params GeoCoordinate[] points) => new(Guid.NewGuid(), Guid.NewGuid(), "Zone", points, true, 10000);
    private static ServiceZone Box(double south, double west, double height, double width) =>
        Zone(new(south, west), new(south, west + width), new(south + height, west + width), new(south + height, west));

    [Fact]
    public void Crossing_contained_and_touching_areas_overlap_and_separate_areas_do_not()
    {
        var middle = Box(15, 44, 1, 1);
        // A cross shares area although neither area holds a corner of the other.
        Assert.True(middle.Overlaps(Box(15.4, 43, 0.2, 3)));
        foreach (var other in new[] { Box(15.2, 44.2, 0.1, 0.1), Box(16, 44, 1, 1), Box(15.5, 44.5, 1, 1) })
        {
            Assert.True(middle.Overlaps(other));
            Assert.True(other.Overlaps(middle));
        }
        Assert.False(middle.Overlaps(Box(16.01, 44, 1, 1)));
    }

    [Fact]
    public void Center_is_inside_even_for_a_bent_area()
    {
        var center = Box(15, 44, 1, 2).Center;
        Assert.Equal((15.5, 45.0), (Math.Round(center.Latitude, 9), Math.Round(center.Longitude, 9)));
        var bent = Zone(new(15, 44), new(15, 45), new(15.05, 45), new(15.05, 44.05), new(16, 44.05), new(16, 44));
        Assert.True(bent.Contains(bent.Center));
    }
}
