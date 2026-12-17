using Nuqla.Domain.Geography;

namespace Nuqla.Domain.Dispatch;

/// <summary>Which trips suit a captain who is on the way home.</summary>
public static class HomewardRule
{
    private const double NearHomeMeters = 2000;

    /// <summary>The trip must end near home, or cover at least half of the way there.</summary>
    public static bool Suits(GeoCoordinate captain, GeoCoordinate home, GeoCoordinate destination)
    {
        var left = destination.DistanceMetersTo(home);
        return left <= NearHomeMeters || left <= captain.DistanceMetersTo(home) / 2;
    }
}
