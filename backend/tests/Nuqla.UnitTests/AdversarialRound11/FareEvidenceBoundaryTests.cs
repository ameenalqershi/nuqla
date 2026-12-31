using Nuqla.Domain.Pricing;
using Nuqla.Domain.Promotions;

namespace Nuqla.UnitTests.AdversarialRound11;

public sealed class FareEvidenceBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();
    private static FareTariff Tariff(DateTimeOffset at) => new(G(), G(), G(), 1, 100, 200, 60, 0, 30, 10000, 1250, at, true);
    private static FareQuote Quote(FareTariff t, long distance = 1500, int duration = 90) =>
        FareCalculator.Issue(G(), G(), G(), t.ZoneId, t.CategoryId, 4, distance, duration, false, t, Now, TimeSpan.FromMinutes(5));
    private static FareRouteEvidence Evidence(FareTariff t, DateTimeOffset at, double lat = 15.4, double lon = 44.3) =>
        new(t.ZoneId, 1, 10000, t.ZoneId, 1, 10000, 1, 15.3, 44.2, lat, lon, at);

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(9)]
    public void EvidenceFromAfterQuoteIssueCannotBeAcceptedByTruncation(int ticks)
    {
        var t = Tariff(Now); var quote = Quote(t);
        Assert.Throws<InvalidOperationException>(() => quote.BindRouteEvidence(Evidence(t, Now.AddTicks(ticks))));
        Assert.Null(quote.RouteEvidence);
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(1500, 0)]
    [InlineData(0, 0)]
    public void ZeroMeasurementCannotBecomeVerifiedRouteQuote(long meters, int seconds)
    {
        var t = Tariff(Now); var quote = Quote(t, meters, seconds);
        var failure = Record.Exception(() => quote.BindRouteEvidence(Evidence(t, Now)));
        Assert.NotNull(failure);
        Assert.Null(quote.RouteEvidence);
    }

    [Fact]
    public void IdenticalCanonicalEndpointsCannotBindVerifiedRoute()
    {
        var t = Tariff(Now); var quote = Quote(t);
        Assert.ThrowsAny<Exception>(() => quote.BindRouteEvidence(Evidence(t, Now, 15.3, 44.2)));
        Assert.Null(quote.RouteEvidence);
    }

    [Fact]
    public void CorrectEvidenceCanBeBoundExactlyOnce()
    {
        var t = Tariff(Now); var quote = Quote(t);
        var evidence = Evidence(t, Now);
        quote.BindRouteEvidence(evidence);
        Assert.True(quote.RouteEvidence!.Matches(evidence));
        Assert.Throws<InvalidOperationException>(() => quote.BindRouteEvidence(Evidence(t, Now)));
        Assert.True(quote.RouteEvidence.Matches(evidence));
    }

    [Fact]
    public void ForeignZoneEvidenceDoesNotReplaceValidQuote()
    {
        var t = Tariff(Now); var quote = Quote(t);
        var other = Tariff(Now);
        Assert.Throws<InvalidOperationException>(() => quote.BindRouteEvidence(Evidence(other, Now)));
        Assert.Null(quote.RouteEvidence);
        quote.BindRouteEvidence(Evidence(t, Now));
    }

    [Fact]
    public void ConsumedQuoteCannotReceiveNewRouteEvidence()
    {
        var t = Tariff(Now); var quote = Quote(t);
        quote.MarkConsumed(G(), Now.AddSeconds(1));
        Assert.Throws<InvalidOperationException>(() => quote.BindRouteEvidence(Evidence(t, Now)));
        Assert.Null(quote.RouteEvidence);
    }

    // Database stores only whole microseconds. An incentive window that
    // collapses on persistence must not be a valid domain campaign.
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(9)]
    public void CampaignCannotHaveAnUnpersistableValidityWindow(int ticks)
    {
        Assert.ThrowsAny<ArgumentException>(() => new IncentiveCampaign(G(), "test", Now, Now.AddTicks(ticks), 1, 100));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(20)]
    public void RepresentableCampaignKeepsExactEndExclusiveBoundary(int ticks)
    {
        var captain = G();
        var campaign = new IncentiveCampaign(G(), "test", Now, Now.AddTicks(ticks), 1, 100);
        Assert.True(campaign.Evaluate(captain, [new(G(), captain, Now)], Now).TargetReached);
        Assert.False(campaign.Evaluate(captain, [new(G(), captain, campaign.ExpiresAt)], campaign.ExpiresAt).TargetReached);
    }
}
