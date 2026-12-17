using Nuqla.Domain.Dispatch;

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
}
