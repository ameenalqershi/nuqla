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

    /// <summary>The meter refuses limits that no policy may have, whoever passes them.</summary>
    [Theory]
    [InlineData(0,10,50,3600,1000)]
    [InlineData(121,10,50,3600,1000)]
    [InlineData(30,double.NaN,50,3600,1000)]
    [InlineData(30,double.PositiveInfinity,50,3600,1000)]
    [InlineData(30,0,50,3600,1000)]
    [InlineData(30,101,50,3600,1000)]
    [InlineData(30,10,double.NaN,3600,1000)]
    [InlineData(30,10,81,3600,1000)]
    [InlineData(30,10,50,59,1000)]
    [InlineData(30,10,50,43201,1000)]
    [InlineData(30,10,50,3600,1)]
    [InlineData(30,10,50,3600,20001)]
    public void Limits_outside_every_policy_are_refused_and_change_nothing(int gap,double accuracy,double speed,int duration,int samples)
    {
        var (_,anchor,meter)=Prepare();
        var next=new LocationObservation(new GeoCoordinate(15.351,44.201),anchor.RecordedAt.AddSeconds(10),5,11);
        Assert.Throws<ArgumentException>(()=>meter.Observe(anchor,next,gap,accuracy,speed,duration,samples));
        Assert.Equal((0L,1,false),(meter.DistanceMillimeters,meter.Samples,meter.Invalidated));
        meter.Observe(anchor,next,30,10,50,3600,1000);
        Assert.Equal(2,meter.Samples);
    }

    /// <summary>The next segment starts at the very fix the last one ended at, not at another with its number and time.</summary>
    [Theory]
    [InlineData(15.349,44.199,5)]
    [InlineData(15.35,44.2,0)]
    [InlineData(15.35,44.2,5.000001)]
    public void A_replaced_fix_never_sets_the_distance(double lat,double lon,double accuracy)
    {
        var (trip,anchor,meter)=Prepare();
        var next=new LocationObservation(new GeoCoordinate(15.351,44.201),anchor.RecordedAt.AddSeconds(10),5,11);
        meter.Observe(new(new GeoCoordinate(lat,lon),anchor.RecordedAt,accuracy,anchor.Sequence),next,30,10,50,3600,1000);
        Assert.Equal((0L,true,null),(meter.DistanceMillimeters,meter.Invalidated,meter.LastFixDigest));

        var (other,start,running)=Prepare();
        running.Observe(start,next,30,10,50,3600,1000);
        Assert.Throws<InvalidOperationException>(()=>running.Seal(other,new(new GeoCoordinate(lat,lon),next.RecordedAt,accuracy,next.Sequence),false,next.RecordedAt));
        Assert.NotNull(running.LastFixDigest);
        running.Seal(other,next,false,next.RecordedAt);
        // Nothing that could reveal a place stays behind.
        Assert.Null(running.LastFixDigest);
    }

    /// <summary>The tracking policy accepts a later sequence of the same instant, so the meter goes on from it:
    /// no time, no distance, no lost trip (#202).</summary>
    [Fact]
    public void A_second_fix_of_the_same_instant_adds_nothing_and_the_meter_goes_on_from_it()
    {
        var (trip,anchor,meter)=Prepare();
        var again=new LocationObservation(new GeoCoordinate(anchor.Point.Latitude+0.00002,anchor.Point.Longitude),anchor.RecordedAt,5,11);
        var policy=new LocationAcceptancePolicy(TimeSpan.FromMinutes(1),TimeSpan.Zero,100);
        Assert.Equal(LocationDecision.Accepted,policy.Evaluate(again,anchor.RecordedAt,anchor));
        meter.Observe(anchor,again,30,10,50,3600,1000);
        Assert.False(meter.Invalidated);
        Assert.Equal((0L,2,11L,anchor.RecordedAt,0),(meter.DistanceMillimeters,meter.Samples,meter.LastSequence,meter.LastRecordedAt,meter.BridgedGaps));
        var next=new LocationObservation(new GeoCoordinate(15.351,44.201),anchor.RecordedAt.AddSeconds(10),5,12);
        meter.Observe(again,next,30,10,50,3600,1000);
        Assert.Equal((long)Math.Floor((again.Point.DistanceMetersTo(next.Point)-10)*1000),meter.DistanceMillimeters);
        Assert.Equal(10,meter.Seal(trip,next,false,next.RecordedAt).DurationSeconds);
    }

    [Theory]
    [InlineData("elsewhere")]
    [InlineData("same sequence")]
    [InlineData("earlier")]
    [InlineData("accuracy")]
    public void A_fix_of_the_same_instant_never_hides_a_broken_stream(string fault)
    {
        var (_,anchor,meter)=Prepare();
        meter.Observe(anchor,new LocationObservation(fault=="elsewhere"?new GeoCoordinate(15.351,44.201):anchor.Point,
            fault=="earlier"?anchor.RecordedAt.AddTicks(-10):anchor.RecordedAt,fault=="accuracy"?11:5,fault=="same sequence"?10:11),30,10,50,3600,1000);
        Assert.True(meter.Invalidated);Assert.Equal((0L,1),(meter.DistanceMillimeters,meter.Samples));
    }
}
