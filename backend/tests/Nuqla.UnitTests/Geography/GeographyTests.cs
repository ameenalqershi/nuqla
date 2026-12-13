using Nuqla.Domain.Geography;

namespace Nuqla.UnitTests.Geography;

public class GeographyTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly GeoCoordinate Center = new(15.35, 44.2);
    private static readonly LocationAcceptancePolicy Policy = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2), 50);
    private static LocationObservation Observe(int seconds = 0, long sequence = 1, double accuracy = 10,
        GeoCoordinate? point = null) => new(point ?? Center, Now.AddSeconds(seconds), accuracy, sequence);

    [Theory]
    [InlineData(91, 0)]
    [InlineData(-91, 0)]
    [InlineData(0, 181)]
    [InlineData(0, -181)]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.PositiveInfinity)]
    public void Invalid_coordinates_are_rejected(double lat, double lon) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new GeoCoordinate(lat, lon));

    [Fact]
    public void Distance_handles_antimeridian_and_antipodes()
    {
        Assert.Equal(0, Center.DistanceMetersTo(Center));
        Assert.InRange(new GeoCoordinate(0, 179.9).DistanceMetersTo(new(0, -179.9)), 22_200, 22_300);
        Assert.InRange(new GeoCoordinate(0, 0).DistanceMetersTo(new(0, 180)), 20_015_000, 20_016_000);
        Assert.Equal(Center.DistanceMetersTo(new(16, 44)), new GeoCoordinate(16, 44).DistanceMetersTo(Center), 6);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Invalid_accuracy_is_rejected(double accuracy) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Observe(accuracy: accuracy));

    [Fact]
    public void Invalid_optional_telemetry_and_sequence_are_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Observe(sequence: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LocationObservation(Center, Now, 10, 1, 360));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LocationObservation(Center, Now, 10, 1, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LocationObservation(Center, Now, 10, 1, null, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LocationObservation(Center, Now, 10, 1, null, double.PositiveInfinity));
        var normalized = new LocationObservation(Center, Now.ToOffset(TimeSpan.FromHours(3)), 10, 0, 359, 0);
        Assert.Equal(TimeSpan.Zero, normalized.RecordedAt.Offset);
        Assert.Equal(Now, normalized.RecordedAt);
    }

    [Theory]
    [InlineData(-31, 10, LocationDecision.Stale)]
    [InlineData(-30, 50, LocationDecision.Accepted)]
    [InlineData(2, 10, LocationDecision.Accepted)]
    [InlineData(3, 10, LocationDecision.Future)]
    [InlineData(0, 50.1, LocationDecision.InsufficientAccuracy)]
    public void Freshness_and_accuracy_use_server_time(int seconds, double accuracy, LocationDecision expected) =>
        Assert.Equal(expected, Policy.Evaluate(Observe(seconds, accuracy: accuracy), Now));

    [Fact]
    public void Replays_and_regressing_timestamps_are_rejected()
    {
        var prior = Observe(-5, 10);
        Assert.Equal(LocationDecision.NonIncreasingSequence, Policy.Evaluate(Observe(-4, 10), Now, prior));
        Assert.Equal(LocationDecision.NonIncreasingSequence, Policy.Evaluate(Observe(-4, 9), Now, prior));
        Assert.Equal(LocationDecision.OutOfOrderTimestamp, Policy.Evaluate(Observe(-6, 11), Now, prior));
        Assert.Equal(LocationDecision.Accepted, Policy.Evaluate(Observe(-5, 11), Now, prior));
    }

    [Fact]
    public void Service_zone_accounts_for_uncertainty_and_wraparound()
    {
        var zone = new CircularServiceZone(Guid.NewGuid(), Center, 1000);
        Assert.Equal(ZoneMembership.Inside, zone.Classify(Observe(accuracy: 1000)));
        Assert.Equal(ZoneMembership.Uncertain, zone.Classify(Observe(accuracy: 1001)));
        Assert.Equal(ZoneMembership.Outside, zone.Classify(Observe(point: new(15.37, 44.2))));
        Assert.Equal(ZoneMembership.Uncertain, zone.Classify(Observe(point: new(15.359, 44.2), accuracy: 50)));
        var wrap = new CircularServiceZone(Guid.NewGuid(), new(0, 179.999), 500);
        Assert.Equal(ZoneMembership.Inside, wrap.Classify(Observe(point: new(0, -179.999))));
    }

    [Fact]
    public void Invalid_policy_and_zone_configuration_are_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LocationAcceptancePolicy(TimeSpan.Zero, TimeSpan.Zero, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LocationAcceptancePolicy(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(-1), 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LocationAcceptancePolicy(TimeSpan.FromSeconds(1), TimeSpan.Zero, double.NaN));
        Assert.Throws<ArgumentException>(() => new CircularServiceZone(Guid.Empty, Center, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CircularServiceZone(Guid.NewGuid(), Center, double.PositiveInfinity));
    }
}
