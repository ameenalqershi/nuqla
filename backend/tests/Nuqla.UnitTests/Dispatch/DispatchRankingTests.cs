using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Identity;

namespace Nuqla.UnitTests.Dispatch;

public sealed class DispatchRankingTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a"), B = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static DispatchRuleValues Only(int eta = 0, int distance = 0, int rating = 0, int fairness = 0) => new(5000, 15, 5, eta, distance, rating, fairness);
    private static Guid First(DispatchRuleValues rules, params DispatchCandidateFacts[] captains) => DispatchRanking.Order(captains, rules)[0].CaptainId;

    [Fact]
    public void EachWeightDecidesByItsOwnMeasure()
    {
        var a = new DispatchCandidateFacts(A, 100, 900, 4.0, 3);
        var b = new DispatchCandidateFacts(B, 200, 500, 4.9, 0);
        Assert.Equal(A, First(Only(eta: 10_000), b, a));
        Assert.Equal(B, First(Only(distance: 10_000), a, b));
        Assert.Equal(B, First(Only(rating: 10_000), a, b));
        Assert.Equal(B, First(Only(fairness: 10_000), a, b));
        Assert.Equal(A, First(Only(eta: 9_000, rating: 1_000), b, a));
    }

    [Fact]
    public void AnUnratedCaptainCountsAsTheAverageAndOrderIsStable()
    {
        var unrated = new DispatchCandidateFacts(A, 100, 500, null, 0);
        var order = DispatchRanking.Order([new(Guid.NewGuid(), 100, 500, 3, 0), unrated, new(B, 100, 500, 5, 0)], Only(rating: 10_000));
        Assert.Equal([B, A], order.Take(2).Select(c => c.CaptainId));
        Assert.Equal(A, First(DispatchRuleValues.Initial(15, 5), unrated with { CaptainId = B }, unrated));
        Assert.Empty(DispatchRanking.Order([], DispatchRuleValues.Initial(15, 5)));
    }

    [Fact]
    public void RulesRefuseValuesThatCannotWork()
    {
        var rules = DispatchRuleValues.Initial(15, 5);
        Assert.True(rules.IsValid);
        foreach (var bad in new[] { rules with { EtaWeight = 4100 }, rules with { EtaWeight = -100, DistanceWeight = 6600 }, rules with { RadiusMeters = 0 },
            rules with { OfferTimeoutSeconds = 5 }, rules with { MaxAttempts = 1 } }) Assert.False(bad.IsValid);
    }

    [Fact]
    public void ACaptainAtThePickupLeavesTheOthersInOrder()
    {
        DispatchCandidateFacts here = new(A, 40, 0, 4, 0), near = new(B, 90, 300, 4, 0), far = new(Guid.NewGuid(), 10, 3000, 4, 0);
        Assert.Equal([here, near, far], DispatchRanking.Order([far, near, here], Only(distance: 10_000)));
        here = here with { EtaSeconds = 0 };
        Assert.Equal([here, near, far with { EtaSeconds = 900 }], DispatchRanking.Order([far with { EtaSeconds = 900 }, near, here], Only(eta: 10_000)));
        // Near and far must still differ enough for the weight to count beside the others.
        var better = far with { EtaSeconds = 100, Rating = 4.2 };
        Assert.Equal([here, near, better], DispatchRanking.Order([better, near, here], Only(distance: 9_000, rating: 1_000)));
        // Metres apart is GPS noise, so arrival time decides between them.
        Assert.Equal(B, First(Only(distance: 10_000), new(A, 30, 5, 4, 0), new(B, 20, 40, 4, 0)));
    }

    [Fact]
    public void ImpossibleFactsAndWeightsAreRefused()
    {
        var good = new DispatchCandidateFacts(A, 100, 500, null, 0);
        var rules = DispatchRuleValues.Initial(15, 5);
        foreach (var bad in new[] { good with { CaptainId = Guid.Empty }, good with { EtaSeconds = -1 }, good with { EtaSeconds = double.NaN },
            good with { DistanceMeters = -0.5 }, good with { DistanceMeters = double.PositiveInfinity }, good with { Rating = 0.9 }, good with { Rating = 5.1 },
            good with { Rating = double.NaN }, good with { RecentTrips = -1 } })
            Assert.Throws<ArgumentException>(() => DispatchRanking.Order([bad, good with { CaptainId = B }], rules));
        foreach (var bad in new[] { rules with { EtaWeight = 4100 }, rules with { EtaWeight = -100, DistanceWeight = 6600 }, Only() })
            Assert.Throws<ArgumentException>(() => DispatchRanking.Order([good], bad));
        // The deployment's own first values may lie outside what the screen allows; only the weights matter here.
        Assert.Single(DispatchRanking.Order([good], DispatchRuleValues.Initial(5, 1)));
        Assert.Single(DispatchRanking.Order([good with { EtaSeconds = 0, DistanceMeters = 0, Rating = 1 }], rules));
    }

    [Fact]
    public void AChangeThatCannotBeNumberedChangesNothing()
    {
        var now = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        var values = DispatchRuleValues.Initial(15, 5);
        var set = new DispatchRuleSet(values, now, long.MaxValue);
        Assert.Throws<OverflowException>(() => set.Change(values with { RadiusMeters = 6000 }, now.AddMinutes(1)));
        Assert.Equal((values, now, long.MaxValue), (set.Values, set.UpdatedAt, set.Version));
        var staff = new StaffSecurityPolicy(new(30, 5), now, long.MaxValue);
        Assert.Throws<OverflowException>(() => staff.Change(new(60, 5), now.AddMinutes(1)));
        Assert.Equal((new StaffSecurity(30, 5), now, long.MaxValue), (staff.Values, staff.UpdatedAt, staff.Version));
    }
}
