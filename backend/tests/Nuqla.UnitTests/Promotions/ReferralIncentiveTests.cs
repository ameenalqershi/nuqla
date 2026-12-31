using Nuqla.Domain.Promotions;

namespace Nuqla.UnitTests.Promotions;

public sealed class ReferralIncentiveTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Captain = Guid.NewGuid();
    private static IncentiveCampaign Campaign => new(Guid.NewGuid(), "Campaign", Start, Start.AddDays(1), 2, 1000);

    [Fact]
    public void ReferralRecordsDistinctAccountsAndNormalizesTime()
    {
        var referrer = Guid.NewGuid(); var referred = Guid.NewGuid();
        var result = ReferralAttribution.Create(referrer, referred, Start, Start.AddMinutes(2).ToOffset(TimeSpan.FromHours(3)),
            TimeSpan.FromMinutes(2));
        Assert.Equal(referrer, result.ReferrerId);
        Assert.Equal(referred, result.ReferredId);
        Assert.Equal(Start.AddMinutes(2), result.AttributedAt);
        Assert.Equal(TimeSpan.Zero, result.AttributedAt.Offset);
    }

    [Fact]
    public void ReferralRejectsSelfAttributionAndInvalidWindow()
    {
        var rider = Guid.NewGuid();
        Assert.Equal("self_referral", Assert.Throws<InvalidOperationException>(() =>
            ReferralAttribution.Create(rider, rider, Start, Start, TimeSpan.Zero)).Message);
        Assert.Equal("referral_window_closed", Assert.Throws<InvalidOperationException>(() =>
            ReferralAttribution.Create(rider, Guid.NewGuid(), Start, Start.AddSeconds(1), TimeSpan.Zero)).Message);
        Assert.Throws<InvalidOperationException>(() =>
            ReferralAttribution.Create(rider, Guid.NewGuid(), Start, Start.AddSeconds(-1), TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentException>(() =>
            ReferralAttribution.Create(rider, Guid.Empty, Start, Start, TimeSpan.Zero));
    }

    [Fact]
    public void IncentiveDeduplicatesTripsAndExcludesOtherCaptainsAndOutsideWindow()
    {
        var campaign = Campaign;
        var trip = new CompletedTripFact(Guid.NewGuid(), Captain, Start);
        var result = campaign.Evaluate(Captain, [trip, trip,
            new(Guid.NewGuid(), Guid.NewGuid(), Start),
            new(Guid.NewGuid(), Captain, Start.AddSeconds(-1)),
            new(Guid.NewGuid(), Captain, campaign.ExpiresAt),
            new(Guid.NewGuid(), Captain, Start.AddHours(2))], Start.AddHours(1));
        Assert.Equal(1, result.Progress);
        Assert.False(result.TargetReached);
        Assert.Null(result.EarnedRewardMinor);
    }

    [Fact]
    public void IncentiveRewardIsSingleEntitlementAndProgressIsCapped()
    {
        var campaign = Campaign;
        var trips = Enumerable.Range(1, 3).Select(i =>
            new CompletedTripFact(Guid.NewGuid(), Captain, Start.AddMinutes(i))).ToArray();
        var result = campaign.Evaluate(Captain, trips, campaign.ExpiresAt.AddDays(1));
        Assert.Equal(2, result.Progress);
        Assert.True(result.TargetReached);
        Assert.Equal(1000L, result.EarnedRewardMinor);
        Assert.Equal(result, campaign.Evaluate(Captain, trips.Reverse(), campaign.ExpiresAt.AddDays(1)));
    }

    [Fact]
    public void ConflictingTripFactsAndInvalidCampaignFailClosed()
    {
        var trip = new CompletedTripFact(Guid.NewGuid(), Captain, Start);
        Assert.Throws<ArgumentException>(() => Campaign.Evaluate(Captain, [trip, trip with { CaptainId = Guid.NewGuid() }], Start));
        Assert.Throws<ArgumentException>(() => Campaign.Evaluate(Captain, [trip with { TripId = Guid.Empty }], Start));
        Assert.Throws<ArgumentException>(() => new IncentiveCampaign(Guid.NewGuid(), "Campaign", Start, Start, 2, 1000));
        Assert.Throws<ArgumentException>(() => new IncentiveCampaign(Guid.NewGuid(), "Campaign", Start, Start.AddDays(1), 0, 1000));
        Assert.Throws<ArgumentException>(() => new IncentiveCampaign(Guid.NewGuid(), "Campaign", Start, Start.AddDays(1), 1, -1));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 9)]
    [InlineData(3, 8)]
    public void CampaignTooShortToStoreIsRefused(int from, int to) =>
        Assert.Throws<ArgumentException>(() => new IncentiveCampaign(Guid.NewGuid(), "Campaign", Start.AddTicks(from), Start.AddTicks(to), 1, 1000));

    [Fact]
    public void CampaignKeepsTheBoundsThatStorageKeeps()
    {
        var campaign = new IncentiveCampaign(Guid.NewGuid(), "Campaign", Start.ToOffset(TimeSpan.FromHours(3)), Start.AddTicks(19), 1, 1000);
        Assert.Equal((Start, Start.AddTicks(10)), (campaign.StartsAt, campaign.ExpiresAt));
        Assert.Equal(TimeSpan.Zero, campaign.StartsAt.Offset);
        Assert.False(campaign.Evaluate(Captain, [new(Guid.NewGuid(), Captain, campaign.ExpiresAt)], Start.AddDays(1)).TargetReached);
    }

    [Fact]
    public void QuoteLessEligibilityNeverPromisesAmount()
    {
        var terms = new PromotionTerms(Guid.NewGuid(), "CODE", "Offer", Start, Start.AddDays(1),
            true, DiscountKind.Percentage, PromotionEligibility.FirstTrip, 1000, null, null, 5, 1, Guid.NewGuid());
        var facts = new CouponAccountFacts(Guid.NewGuid(), 0, 0, 0);
        var preview = CouponPolicy.EvaluateEligibility(terms, "CODE", facts, Start);
        Assert.True(preview.Eligible);
        Assert.Null(preview.DiscountMinor);
        Assert.False(CouponPolicy.EvaluateEligibility(terms, "CODE", facts with { CompletedTrips = 1 }, Start).Eligible);
        Assert.False(CouponPolicy.EvaluateEligibility(terms, "CODE", facts with { TotalRedemptions = 1, ActorRedemptions = 1 }, Start).Eligible);
    }
}
