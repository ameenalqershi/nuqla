using Nuqla.Domain.Promotions;

namespace Nuqla.UnitTests.Promotions;

public class CouponPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid City = Guid.NewGuid();
    private static CouponContext Context => new(Actor, Guid.NewGuid(), Actor, Now.AddMinutes(1), 1001, 0, 0, 0, false, City);
    private static PromotionTerms Terms(bool enabled = true, PromotionEligibility eligibility = PromotionEligibility.All,
        int? quota = null, int? actorQuota = null, long? max = null, int bp = 5000,
        DateTimeOffset? start = null, DateTimeOffset? end = null) =>
        new(Guid.NewGuid(), "CODE", "Offer", start ?? Now.AddDays(-1), end ?? Now.AddDays(1),
            enabled, DiscountKind.Percentage, eligibility, bp, null, max, quota, actorQuota, City);

    private static CouponDecision Check(PromotionTerms terms, CouponContext? context = null,
        string code = "CODE", DiscountRounding rounding = DiscountRounding.Down) =>
        CouponPolicy.Evaluate(terms, code, context ?? Context, Now, rounding);

    [Fact]
    public void PercentageUsesExplicitRounding()
    {
        Assert.Equal(500L, Check(Terms()).DiscountMinor);
        Assert.Equal(501L, Check(Terms(), rounding: DiscountRounding.NearestTiesUp).DiscountMinor);
    }

    [Fact]
    public void FixedAndPercentageAreBoundedByCapAndFare()
    {
        Assert.Equal(50L, Check(Terms(max: 50)).DiscountMinor);
        var fixedTerms = new PromotionTerms(Guid.NewGuid(), "CODE", "Offer", Now.AddDays(-1), Now.AddDays(1),
            true, DiscountKind.Fixed, PromotionEligibility.All, null, 5000, null, null, null, City);
        Assert.Equal(1001L, Check(fixedTerms).DiscountMinor);
        Assert.Equal(0L, Check(fixedTerms, Context with { FareMinor = 0 }).DiscountMinor);
    }

    [Fact]
    public void MaximumFareDoesNotOverflow()
    {
        Assert.Equal(long.MaxValue, Check(Terms(bp: 10000), Context with { FareMinor = long.MaxValue }).DiscountMinor);
    }

    [Fact]
    public void ScopeAndQuoteExpiryAreEnforced()
    {
        Assert.Equal("resource_scope_denied", Check(Terms(), Context with { QuoteOwnerId = Guid.NewGuid() }).ReasonCode);
        Assert.Equal("quote_expired", Check(Terms(), Context with { QuoteExpiresAt = Now }).ReasonCode);
    }

    [Fact]
    public void ValidityWindowIsStartInclusiveEndExclusive()
    {
        Assert.True(Check(Terms(start: Now)).Eligible);
        Assert.False(Check(Terms(end: Now)).Eligible);
        Assert.False(Check(Terms(start: Now.AddSeconds(1))).Eligible);
        Assert.False(Check(Terms(enabled: false)).Eligible);
    }

    [Fact]
    public void EligibilityAndQuotaAreEnforced()
    {
        Assert.False(Check(Terms(eligibility: PromotionEligibility.FirstTrip), Context with { CompletedTrips = 1 }).Eligible);
        Assert.True(Check(Terms(eligibility: PromotionEligibility.FirstTrip)).Eligible);
        Assert.False(Check(Terms(quota: 2), Context with { TotalRedemptions = 2 }).Eligible);
        Assert.False(Check(Terms(actorQuota: 1), Context with { TotalRedemptions = 2, ActorRedemptions = 1 }).Eligible);
        Assert.True(Check(Terms(quota: 2, actorQuota: 2), Context with { TotalRedemptions = 1, ActorRedemptions = 1 }).Eligible);
    }

    [Fact]
    public void AnOfferOfOneCityNeverDiscountsATripThatStartsInAnother()
    {
        var other = Check(Terms(), Context with { TripCityId = Guid.NewGuid() });
        Assert.False(other.Eligible);
        Assert.Null(other.DiscountMinor);
        Assert.Equal("coupon_ineligible", other.ReasonCode);
        var unknown = Check(Terms(), Context with { TripCityId = null });
        Assert.False(unknown.Eligible);
        Assert.Equal("coupon_ineligible", unknown.ReasonCode);
        Assert.Equal(500L, Check(Terms(), Context with { TripCityId = City }).DiscountMinor);
    }

    [Fact]
    public void EveryOfferNeedsACity() =>
        Assert.Throws<ArgumentException>(() => new PromotionTerms(Guid.NewGuid(), "CODE", "Offer", Now, Now.AddDays(1),
            true, DiscountKind.Percentage, PromotionEligibility.All, 5000, null, null, null, null, Guid.Empty));

    [Fact]
    public void ReplayAndIncorrectCodeDoNotGrantDiscount()
    {
        Assert.Null(Check(Terms(), Context with { AlreadyRedeemedForQuote = true }).DiscountMinor);
        Assert.False(Check(Terms(), code: "code").Eligible);
        Assert.False(Check(Terms(), code: "OTHER").Eligible);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10001)]
    public void InvalidPercentageRejected(int bp) => Assert.Throws<ArgumentException>(() => Terms(bp: bp));

    [Fact]
    public void InvalidTermsAndContextRejected()
    {
        Assert.Throws<ArgumentException>(() => Terms(quota: 0));
        Assert.Throws<ArgumentException>(() => Terms(start: Now, end: Now));
        Assert.Throws<ArgumentException>(() => Check(Terms(), Context with { FareMinor = -1 }));
        Assert.Throws<ArgumentException>(() => Check(Terms(), Context with { ActorRedemptions = 2, TotalRedemptions = 1 }));
        Assert.Throws<ArgumentException>(() => Check(Terms(), rounding: (DiscountRounding)99));
    }
    [Fact]
    public void PromotionValidityMatchesPostgresMicrosecondsWithoutExtendingDeadline()
    {
        var terms = Terms(start: Now.AddTicks(7).ToOffset(TimeSpan.FromHours(3)),
            end: Now.AddMinutes(1).AddTicks(9));
        Assert.Equal(Now, terms.ValidFrom);
        Assert.Equal(Now.AddMinutes(1), terms.ValidTo);
        Assert.Equal(TimeSpan.Zero, terms.ValidFrom.Offset);
        Assert.Throws<ArgumentException>(() => Terms(start: Now.AddTicks(1), end: Now.AddTicks(9)));
        Assert.False(Check(Terms(end: Now.AddTicks(9))).Eligible);
    }
}
