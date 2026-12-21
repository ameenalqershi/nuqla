using Nuqla.Domain.Geography;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Promotions;
using Nuqla.Domain.Trips;

namespace Nuqla.UnitTests.AdversarialLifecycle;

public sealed class TripPromotionLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026,12,22,0,0,0,TimeSpan.Zero);
    private static Guid G()=>Guid.NewGuid();
    private static (TripLifecycle Trip,LocationObservation Anchor,TripMeter Meter) Prepare()
    {
        var rider=G(); var zone=G(); var category=G();
        var tariff=new FareTariff(G(),zone,category,1,100,200,60,0,30,10000,1250,Now,true);
        var fare=FareCalculator.Issue(rider,G(),G(),zone,category,4,1500,90,false,tariff,Now,TimeSpan.FromMinutes(5));
        fare.BindRouteEvidence(new(zone,1,10000,zone,1,10000,1,15.35,44.2,15.4,44.3,Now));
        var id=G();fare.MarkConsumed(id,Now.AddSeconds(1));
        var trip=TripLifecycle.CreateSearching(id,rider,InitialCashPolicy.MethodId,fare);
        var captain=G();trip.Assign(1,captain,G(),Now.AddSeconds(2));
        trip.MarkArrived(2,captain,Now.AddSeconds(3));trip.MarkStarted(3,captain,Now.AddSeconds(4));
        var a=new LocationObservation(trip.PickupPoint,trip.StartedAt!.Value,5,10);
        return(trip,a,new TripMeter(trip,G(),G(),1,new string('a',64),a));
    }
    [Fact]
    public void Accepted_stationary_equal_timestamp_sample_should_not_destroy_meter_continuity()
    {
        // Cross-domain consistency: tracking can reject the ambiguous sample, or
        // the meter can handle the stationary accepted sample without invalidation.
        var (_,a,meter)=Prepare();
        var policy=new LocationAcceptancePolicy(TimeSpan.FromMinutes(1),TimeSpan.Zero,10);
        var next=new LocationObservation(a.Point,a.RecordedAt,5,a.Sequence+1);
        var decision=policy.Evaluate(next,a.RecordedAt,a);
        if(decision==LocationDecision.Accepted) meter.Observe(a,next,30,10,50,3600,1000);
        Assert.True(decision!=LocationDecision.Accepted || !meter.Invalidated,
            $"Tracking={decision} but meter invalidated={meter.Invalidated} for stationary sample at identical timestamp.");
    }
    [Fact]
    public void Later_stationary_observation_preserves_meter_without_billing_jitter()
    {
        var (_,a,meter)=Prepare();
        var n=new LocationObservation(a.Point,a.RecordedAt.AddSeconds(1),5,a.Sequence+1);
        meter.Observe(a,n,30,10,50,3600,1000);
        Assert.False(meter.Invalidated);
        Assert.Equal(0L,meter.DistanceMillimeters);Assert.Equal(2,meter.Samples);
    }
    [Fact]
    public void Started_trip_cannot_be_reassigned_even_by_correct_captain()
    {
        var (trip,_,_)=Prepare();var v=trip.Version;
        Assert.Throws<InvalidOperationException>(()=>trip.ReleaseForReassignment(v,trip.CaptainId!.Value,trip.OfferId!.Value,Now.AddMinutes(1)));
        Assert.Equal(v,trip.Version);Assert.Equal(TripLifecycleStatus.InProgress,trip.Status);
    }
    [Theory]
    [InlineData("code")]
    [InlineData("title")]
    public void Promotion_terms_reject_unstorable_text(string field)
    {
        Assert.ThrowsAny<ArgumentException>(()=>new PromotionTerms(G(),field=="code"?"left\0right":"CODE",
            field=="title"?"left\0right":"Title",Now,Now.AddDays(1),true,DiscountKind.Fixed,
            PromotionEligibility.All,null,10,null,5,2,G()));
    }
    [Fact]
    public void Wallet_transfer_rejects_unstorable_internal_notes()
    {
        Assert.ThrowsAny<ArgumentException>(()=>new WalletTransfer(G(),G(),100,"left\0right",Now,TimeSpan.FromMinutes(5)));
    }
}
