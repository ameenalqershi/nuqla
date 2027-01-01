using Nuqla.Domain.Geography;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;

namespace Nuqla.UnitTests.Regression.Round10;

public sealed class MeterIntegrityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();

    private static (TripLifecycle Trip, LocationObservation Anchor, TripMeter Meter) Prepare()
    {
        var rider = G(); var zone = G(); var category = G();
        var tariff = new FareTariff(G(), zone, category, 1, 100, 200, 60, 0, 30, 10000, 1250, Now, true);
        var fare = FareCalculator.Issue(rider, G(), G(), zone, category, 4, 1500, 90, false, tariff, Now, TimeSpan.FromMinutes(5));
        fare.BindRouteEvidence(new(zone, 1, 10000, zone, 1, 10000, 1, 15.35, 44.2, 15.4, 44.3, Now));
        var id = G(); fare.MarkConsumed(id, Now.AddSeconds(1));
        var trip = TripLifecycle.CreateSearching(id, rider, InitialCashPolicy.MethodId, fare);
        var captain = G();
        trip.Assign(1, captain, G(), Now.AddSeconds(2));
        trip.MarkArrived(2, captain, Now.AddSeconds(3));
        trip.MarkStarted(3, captain, Now.AddSeconds(4));
        var anchor = new LocationObservation(trip.PickupPoint, trip.StartedAt!.Value, 5, 10);
        return (trip, anchor, new TripMeter(trip, G(), G(), 1, new string('a', 64), anchor));
    }

    private static LocationObservation Next(LocationObservation a) =>
        new(new GeoCoordinate(15.351, 44.201), a.RecordedAt.AddSeconds(10), 5, 11);

    // The application validates its policy first. These cases independently
    // qualify the domain boundary against corrupt trusted policy inputs.
    [Theory]
    [InlineData(0, 10, 50, 3600, 1000)]
    [InlineData(-1, 10, 50, 3600, 1000)]
    [InlineData(121, 10, 50, 3600, 1000)]
    [InlineData(30, double.NaN, 50, 3600, 1000)]
    [InlineData(30, double.PositiveInfinity, 50, 3600, 1000)]
    [InlineData(30, 101, 50, 3600, 1000)]
    [InlineData(30, 10, double.NaN, 3600, 1000)]
    [InlineData(30, 10, double.PositiveInfinity, 3600, 1000)]
    [InlineData(30, 10, 81, 3600, 1000)]
    [InlineData(30, 10, 50, 43201, 1000)]
    [InlineData(30, 10, 50, 3600, 20001)]
    public void CorruptMeterPolicyCannotAccrueBillableDistance(int gap, double accuracy, double speed, int duration, int samples)
    {
        var (_, anchor, meter) = Prepare();
        var ex = Record.Exception(() => meter.Observe(anchor, Next(anchor), gap, accuracy, speed, duration, samples));
        if (ex is not null) Assert.IsAssignableFrom<ArgumentException>(ex);
        else Assert.True(meter.Invalidated);
        Assert.Equal(0L, meter.DistanceMillimeters);
        Assert.Equal(1, meter.Samples);
    }

    // Same sequence/time is not identical evidence if the coordinates or
    // accuracy were substituted. Production tracking has additional guards.
    [Theory]
    [InlineData(15.349, 44.199, 5)]
    [InlineData(15.350, 44.200, 0)]
    [InlineData(15.351, 44.201, 5)]
    public void PriorObservationWithChangedGeometryCannotChangeMeasuredFareEvidence(double lat, double lon, double accuracy)
    {
        var (trip, anchor, meter) = Prepare();
        var next = Next(anchor);
        var correct = new TripMeter(trip, G(), G(), 1, new string('a', 64), anchor);
        correct.Observe(anchor, next, 30, 10, 50, 3600, 1000);
        var substitute = new LocationObservation(new(lat, lon), anchor.RecordedAt, accuracy, anchor.Sequence);
        var ex = Record.Exception(() => meter.Observe(substitute, next, 30, 10, 50, 3600, 1000));
        if (ex is not null) Assert.IsAssignableFrom<ArgumentException>(ex);
        else if (!meter.Invalidated) Assert.Equal(correct.DistanceMillimeters, meter.DistanceMillimeters);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void RegressingObservationTimeNeverAccruesDistance(int seconds)
    {
        var (_, anchor, meter) = Prepare();
        var point = new LocationObservation(new(15.351, 44.201), anchor.RecordedAt.AddSeconds(seconds), 5, 11);
        meter.Observe(anchor, point, 30, 10, 50, 3600, 1000);
        Assert.True(meter.Invalidated);
        Assert.Equal(0L, meter.DistanceMillimeters);
    }

    [Fact]
    public void InvalidatedMeterCannotResumeAccruingDistance()
    {
        var (_, anchor, meter) = Prepare();
        meter.Observe(null, Next(anchor), 30, 10, 50, 3600, 1000);
        meter.Observe(anchor, Next(anchor), 30, 10, 50, 3600, 1000);
        Assert.True(meter.Invalidated);
        Assert.Equal((0L, 1), (meter.DistanceMillimeters, meter.Samples));
    }

    [Fact]
    public void SealWithWrongTripDoesNotConsumeEvidence()
    {
        var (trip, anchor, meter) = Prepare();
        var next = Next(anchor);
        meter.Observe(anchor, next, 30, 10, 50, 3600, 1000);
        Assert.Throws<InvalidOperationException>(() => meter.Seal(Prepare().Trip, next, false, next.RecordedAt));
        Assert.Null(meter.SealedAt);
        var evidence = meter.Seal(trip, next, false, next.RecordedAt);
        Assert.Equal(meter.DistanceMillimeters / 1000, evidence.DistanceMeters);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void FutureLatestFixCannotSealMeter(int seconds)
    {
        var (trip, anchor, meter) = Prepare();
        var next = Next(anchor);
        meter.Observe(anchor, next, 30, 10, 50, 3600, 1000);
        Assert.Throws<InvalidOperationException>(() => meter.Seal(trip, next, false, next.RecordedAt.AddSeconds(-seconds)));
        Assert.Null(meter.SealedAt);
    }

    [Fact]
    public void EstimateDoesNotChargeMoreThanBookedFareWhenMeterInvalid()
    {
        var (trip, _, _) = Prepare();
        var captain = trip.CaptainId!.Value;
        trip.MarkCompletedAtEstimate(trip.Version, captain, TripCompletionEvidence.AtEstimate(G(), long.MaxValue), Now.AddMinutes(2));
        Assert.Equal(trip.QuotedFareMinor, trip.FinalFareMinor);
        Assert.Equal(trip.QuotedCommissionMinor, trip.FinalCommissionMinor);
        Assert.Equal(TripFareBasis.Estimated, trip.FareBasis);
    }
}
