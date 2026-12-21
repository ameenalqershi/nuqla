using Nuqla.Domain.Geography;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;

namespace Nuqla.UnitTests.Trips;
public sealed class TripMeterTests
{
    private static (TripLifecycle Trip,LocationObservation Anchor,TripMeter Meter) Prepare()
    {
        var at=new DateTimeOffset(2026,12,16,0,0,0,TimeSpan.Zero);
        var rider=Guid.NewGuid();var zone=Guid.NewGuid();var category=Guid.NewGuid();
        var tariff=new FareTariff(Guid.NewGuid(),zone,category,1,100,200,60,0,30,10000,1250,at,true);
        var fare=FareCalculator.Issue(rider,Guid.NewGuid(),Guid.NewGuid(),zone,category,4,1500,90,false,tariff,at,TimeSpan.FromMinutes(5));
        fare.BindRouteEvidence(new(zone,1,10000,zone,1,10000,1,15.35,44.2,15.4,44.3,at));
        var id=Guid.NewGuid();fare.MarkConsumed(id,at.AddSeconds(1));
        var trip=TripLifecycle.CreateSearching(id,rider,InitialCashPolicy.MethodId,fare);
        var captain=Guid.NewGuid();
        trip.Assign(1,captain,Guid.NewGuid(),at.AddSeconds(2));
        trip.MarkArrived(2,captain,at.AddSeconds(3));
        trip.MarkStarted(3,captain,at.AddSeconds(4));
        var anchor=new LocationObservation(trip.PickupPoint,trip.StartedAt!.Value,5,10);
        return(trip,anchor,new TripMeter(trip,Guid.NewGuid(),Guid.NewGuid(),1,new string('a',64),anchor));
    }

    [Theory]
    [InlineData("accuracy")]
    [InlineData("jump")]
    [InlineData("missing")]
    [InlineData("duplicate")]
    public void Broken_continuity_invalidates_without_fabricating_distance(string fault)
    {
        var (trip,anchor,meter)=Prepare();
        var candidate=new LocationObservation(new GeoCoordinate(15.3501,44.2001),anchor.RecordedAt.AddSeconds(10),5,11);
        LocationObservation? previous=anchor;
        if(fault=="accuracy")candidate=new(candidate.Point,candidate.RecordedAt,100,11);
        if(fault=="jump")candidate=new(new GeoCoordinate(16,45),candidate.RecordedAt,5,11);
        if(fault=="missing")previous=null;
        if(fault=="duplicate")candidate=new(candidate.Point,candidate.RecordedAt,5,10);
        meter.Observe(previous,candidate,30,10,50,3600,1000);
        Assert.True(meter.Invalidated);Assert.Equal(0,meter.DistanceMillimeters);
        Assert.Throws<InvalidOperationException>(()=>meter.Seal(trip,candidate,false,candidate.RecordedAt));
    }
    [Fact]
    public void Valid_segments_are_conservative_and_sealed_once()
    {
        var (trip,anchor,meter)=Prepare();
        var next=new LocationObservation(new GeoCoordinate(15.351,44.201),anchor.RecordedAt.AddSeconds(10),5,11);
        meter.Observe(anchor,next,30,10,50,3600,1000);
        var expected=(long)Math.Floor(Math.Max(0,anchor.Point.DistanceMetersTo(next.Point)-10)*1000);
        Assert.Equal(expected,meter.DistanceMillimeters);
        Assert.Equal(2,meter.Samples);
        var evidence=meter.Seal(trip,next,false,next.RecordedAt);
        Assert.Equal(expected/1000,evidence.DistanceMeters);Assert.Equal(10,evidence.DurationSeconds);
        Assert.Equal(meter.EvidenceId,evidence.EvidenceId);
        Assert.Throws<InvalidOperationException>(()=>meter.Seal(trip,next,false,next.RecordedAt));
        Assert.Throws<InvalidOperationException>(()=>meter.Invalidate());
    }

    /// <summary>A gap over the policy maximum at a plausible straight-line speed is bridged: the
    /// conservative straight line is billed, the gap is counted and the meter can still be sealed.</summary>
    [Fact]
    public void A_gap_at_a_plausible_speed_is_bridged_with_the_straight_line_and_counted()
    {
        var (trip,anchor,meter)=Prepare();
        var next=new LocationObservation(new GeoCoordinate(15.352,44.2),anchor.RecordedAt.AddSeconds(45),5,11);
        meter.Observe(anchor,next,30,10,50,3600,1000);
        var expected=(long)Math.Floor(Math.Max(0,anchor.Point.DistanceMetersTo(next.Point)-10)*1000);
        Assert.False(meter.Invalidated);
        Assert.Equal((expected,2,1,(DateTimeOffset?)next.RecordedAt),(meter.DistanceMillimeters,meter.Samples,meter.BridgedGaps,meter.LastGapBridgedAt));
        var evidence=meter.Seal(trip,next,false,next.RecordedAt);
        Assert.Equal((expected/1000,45),(evidence.DistanceMeters,evidence.DurationSeconds));
    }

    /// <summary>A long gap whose straight line would need an implausible speed is still a jump.</summary>
    [Fact]
    public void A_gap_at_an_implausible_speed_invalidates_the_meter()
    {
        var (_,anchor,meter)=Prepare();
        var far=new LocationObservation(new GeoCoordinate(15.4,44.2),anchor.RecordedAt.AddSeconds(60),5,11);
        meter.Observe(anchor,far,30,10,50,3600,1000);
        Assert.True(meter.Invalidated);Assert.Equal((0L,0,1),(meter.DistanceMillimeters,meter.BridgedGaps,meter.Samples));
    }
}
