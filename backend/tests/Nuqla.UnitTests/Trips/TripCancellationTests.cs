using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;

namespace Nuqla.UnitTests.Trips;
public sealed class TripCancellationTests
{
    [Fact]
    public void Quote_requires_exact_actor_reason_version_policy_and_deadline()
    {
        var at=new DateTimeOffset(2026,12,16,0,0,0,TimeSpan.Zero);
        var rider=Guid.NewGuid();var zone=Guid.NewGuid();var cat=Guid.NewGuid();
        var tariff=new FareTariff(Guid.NewGuid(),zone,cat,1,100,200,60,0,30,10000,1250,at,true);
        var fare=FareCalculator.Issue(rider,Guid.NewGuid(),Guid.NewGuid(),zone,cat,4,1500,90,false,tariff,at,TimeSpan.FromMinutes(5));
        fare.BindRouteEvidence(new(zone,1,10000,zone,1,10000,1,15.35,44.2,15.4,44.3,at));
        var id=Guid.NewGuid();fare.MarkConsumed(id,at.AddSeconds(1));
        var trip=TripLifecycle.CreateSearching(id,rider,InitialCashPolicy.MethodId,fare);
        var policy=Guid.NewGuid();
        var issued=at.AddSeconds(2);
        Assert.Throws<ArgumentException>(()=>new TripCancellationQuote(Guid.NewGuid(),trip,Guid.NewGuid(),"rider","changed",policy,1,issued,TimeSpan.FromMinutes(1)));
        var quote=new TripCancellationQuote(Guid.NewGuid(),trip,rider,"rider","changed",policy,1,issued,TimeSpan.FromMinutes(1));
        Assert.False(quote.Allows(trip,rider,"rider","changed",policy,1,issued.AddMinutes(1)));
        Assert.False(quote.Allows(trip,rider,"rider","other",policy,1,issued));
        Assert.False(quote.Allows(trip,rider,"rider","changed",policy,2,issued));
        Assert.Throws<InvalidOperationException>(()=>trip.CancelBeforeStart(2,quote,rider,"rider","changed",policy,1,issued));
        var captain=Guid.NewGuid();
        trip.Assign(1,captain,Guid.NewGuid(),issued.AddSeconds(1));
        Assert.False(quote.Allows(trip,rider,"rider","changed",policy,1,issued.AddSeconds(1)));
        var next=new TripCancellationQuote(Guid.NewGuid(),trip,captain,"captain","changed",policy,1,issued.AddSeconds(2),TimeSpan.FromMinutes(1));
        trip.CancelBeforeStart(2,next,captain,"captain","changed",policy,1,issued.AddSeconds(3));
        Assert.Equal(TripLifecycleStatus.Cancelled,trip.Status);
        Assert.Equal(3,trip.Version);
        Assert.Equal(captain,trip.CaptainId);
        Assert.Equal(next.Id,trip.CancellationQuoteId);
        Assert.Equal("changed",trip.CancellationReasonCode);
        Assert.False(trip.CanCancelBeforeStart);
        Assert.Throws<InvalidOperationException>(()=>trip.MarkArrived(3,captain,issued.AddSeconds(4)));
        Assert.Throws<InvalidOperationException>(()=>trip.CancelBeforeStart(3,next,captain,"captain","changed",policy,1,issued.AddSeconds(4)));
    }
}
