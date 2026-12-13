using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Promotions;

namespace Nuqla.UnitTests.Pricing;

// Qualification only: exercise actual independently implemented domain types together.
// Route measurements are explicit test inputs; this does not exercise Google routing,
// production EF registration, a real booking or promotion redemption.
public sealed class CrossAgentPricingCompatibilityTests
{
    [Fact]
    public void TrustedZoneCategoryAndQuoteFactsComposeWithCouponPolicy()
    {
        var now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        var rider = Guid.NewGuid();
        var pickup = Guid.NewGuid();
        var destination = Guid.NewGuid();
        var zone = new ServiceZone(Guid.NewGuid(), Guid.NewGuid(), "Test zone",
            [new(15, 44), new(15, 45), new(16, 45), new(16, 44)], true, 10000);
        var category = new FleetCategory(Guid.NewGuid(), "Test category", 4, true, null);
        Assert.True(zone.Contains(new GeoCoordinate(15.3, 44.2)));
        Assert.True(zone.Contains(new GeoCoordinate(15.4, 44.3)));
        Assert.True(category.Enabled);
        Assert.True(category.Seats >= 2);
        var tariff = new FareTariff(Guid.NewGuid(), zone.Id, category.Id, 1, 100, 200, 60,
            0, 30, 15000, 1250, now, true);
        var quote = FareCalculator.Issue(rider, pickup, destination, zone.Id, category.Id, category.Seats,
            1500, 90, false, tariff, now, TimeSpan.FromMinutes(5));
        Assert.Equal(490L, quote.AmountMinorUnits);
        Assert.Equal(4, quote.Seats);
        Assert.Equal(zone.Id, quote.ZoneId);
        Assert.Equal(category.Id, quote.CategoryId);
        var terms = new PromotionTerms(Guid.NewGuid(), "TEST", "Qualification only",
            now.AddMinutes(-1), now.AddMinutes(10), true, DiscountKind.Percentage,
            PromotionEligibility.All, 1000, null, null, 100, 1);
        CouponDecision Evaluate(Guid owner, DateTimeOffset time, bool alreadyRedeemed = false) =>
            CouponPolicy.Evaluate(terms, "TEST", new CouponContext(owner, quote.Id, quote.RiderId,
                quote.ExpiresAt, quote.AmountMinorUnits, 0, 0, 0, alreadyRedeemed), time,
                DiscountRounding.NearestTiesUp);
        Assert.True(Evaluate(rider, now).Eligible);
        Assert.Equal(49L, Evaluate(rider, now).DiscountMinor);
        Assert.False(Evaluate(Guid.NewGuid(), now).Eligible);
        Assert.False(Evaluate(rider, quote.ExpiresAt).Eligible);
        Assert.False(Evaluate(rider, now, true).Eligible);
        Assert.False(quote.CanBook(rider, pickup, destination, zone.Id, category.Id, 5, category.Seats, tariff, now));
        Assert.False(quote.CanBook(rider, pickup, destination, Guid.NewGuid(), category.Id, 1, category.Seats, tariff, now));
        quote.MarkConsumed(Guid.NewGuid(), now);
        Assert.False(quote.CanBook(rider, pickup, destination, zone.Id, category.Id, 1, category.Seats, tariff, now));
        // No discount is applied to the fare until the owner-approved commission/subsidy policy
        // and atomic coupon redemption are both implemented.
        Assert.Equal(490L, quote.AmountMinorUnits);
    }
}
