using Nuqla.Domain.Dispatch;

namespace Nuqla.UnitTests.Regression.Round07;

public sealed class DispatchRankingBoundaryTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-000000000003");

    private static DispatchRuleValues DistanceOnly => new(5000, 15, 5, 0, 10000, 0, 0);

    // A captain at the pickup must not collapse the distance score of EVERY
    // other captain to the same value. Only distance is weighted here.
    [Theory]
    [InlineData(0, 10, 100)]
    [InlineData(0, 100, 1000)]
    [InlineData(0, 1, 5000)]
    public void ZeroDistanceCandidateDoesNotEraseDistanceRanking(double zero, double near, double far)
    {
        var ordered = DispatchRanking.Order(
            [new(A, 5, far, 4, 0), new(B, 20, near, 4, 0), new(C, 10, zero, 4, 0)], DistanceOnly);
        Assert.Equal(new[] { C, B, A }, ordered.Select(x => x.CaptainId));
    }

    [Fact]
    public void PositiveDistanceRankingIsIndependentOfEtaWhenDistanceHasAllWeight()
    {
        var ordered = DispatchRanking.Order(
            [new(A, 5, 100, 4, 0), new(B, 20, 10, 4, 0), new(C, 10, 1, 4, 0)], DistanceOnly);
        Assert.Equal(new[] { C, B, A }, ordered.Select(x => x.CaptainId));
    }

    // Domain hardening: malformed trusted facts should fail closed, not
    // silently produce rankings. These are not claims of HTTP exploitability.
    [Theory]
    [InlineData(-1, 100, 4, 0)]
    [InlineData(10, -1, 4, 0)]
    [InlineData(double.NaN, 100, 4, 0)]
    [InlineData(10, double.PositiveInfinity, 4, 0)]
    [InlineData(10, 100, 0, 0)]
    [InlineData(10, 100, 6, 0)]
    [InlineData(10, 100, 4, -1)]
    public void InvalidCandidateFactsFailClosed(double eta, double distance, double rating, int trips)
    {
        Assert.ThrowsAny<ArgumentException>(() => DispatchRanking.Order(
            [new(A, eta, distance, rating, trips), new(B, 10, 100, 4, 0)],
            DispatchRuleValues.Initial(15, 5)));
    }

    [Fact]
    public void InvalidWeightConfigurationFailsClosed()
    {
        Assert.ThrowsAny<ArgumentException>(() => DispatchRanking.Order(
            [new(A, 10, 100, 4, 0), new(B, 20, 200, 4, 0)],
            DistanceOnly with { DistanceWeight = -1 }));
    }

    [Fact]
    public void UnratedCaptainHasNeutralScoreBetweenTwoRatedCaptains()
    {
        var rules = DistanceOnly with { DistanceWeight = 0, RatingWeight = 10000 };
        var ordered = DispatchRanking.Order(
            [new(A, 1, 100, 1, 0), new(B, 1, 100, null, 0), new(C, 1, 100, 5, 0)], rules);
        Assert.Equal(new[] { C, B, A }, ordered.Select(x => x.CaptainId));
    }
}
