using Nuqla.Domain.Pricing;

namespace Nuqla.UnitTests.Pricing;

public sealed class FareQuotePresentationTests
{
    [Fact]
    public void Only_exact_verified_addresses_and_valid_issued_eta_can_be_persisted()
    {
        var at=DateTimeOffset.UtcNow;
        var zone=Guid.NewGuid();var category=Guid.NewGuid();var rider=Guid.NewGuid();
        var tariff=new FareTariff(Guid.NewGuid(),zone,category,1,100,200,60,0,30,10000,1250,at,true);
        var quote=FareCalculator.Issue(rider,Guid.NewGuid(),Guid.NewGuid(),zone,category,4,1500,90,false,tariff,at,TimeSpan.FromMinutes(5));
        var facts=new VerifiedFarePresentation(new(quote.PickupId,"Origin","Provider origin",15.35,44.2),
            new(quote.DestinationId,"Destination","Provider destination",15.4,44.3),"Verified category",35,60);
        Assert.Throws<ArgumentException>(()=>new FareQuotePresentation(quote,facts));
        quote.BindRouteEvidence(new(zone,1,10000,zone,1,10000,1,15.35,44.2,15.4,44.3,at));
        Assert.Throws<ArgumentException>(()=>new FareQuotePresentation(quote,facts with{Pickup=facts.Pickup with{Id=Guid.NewGuid()}}));
        Assert.Throws<ArgumentException>(()=>new FareQuotePresentation(quote,facts with{Destination=facts.Destination with{Latitude=15.5}}));
        Assert.Throws<ArgumentException>(()=>new FareQuotePresentation(quote,facts with{CategoryName=""}));
        Assert.Throws<ArgumentException>(()=>new FareQuotePresentation(quote,facts with{PickupEtaMinSeconds=61}));
        var verified=new FareQuotePresentation(quote,facts);
        Assert.Equal(quote.Id,verified.QuoteId);
        Assert.Equal(facts.Pickup.FormattedAddress,verified.PickupAddress);
        Assert.Equal(facts.PickupEtaMaxSeconds,verified.PickupEtaMaxSeconds);
        quote.MarkConsumed(Guid.NewGuid(),at.AddSeconds(1));
        Assert.Throws<ArgumentException>(()=>new FareQuotePresentation(quote,facts));
    }
}
