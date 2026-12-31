using Nuqla.Domain.Pricing;

namespace Nuqla.UnitTests.Pricing;

public sealed class FareEvidenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid Zone = Guid.NewGuid(), Category = Guid.NewGuid();

    private static FareTariff Tariff(DateTimeOffset from) => new(Guid.NewGuid(), Zone, Category, 1, 100, 200, 60, 0, 30, 10000, 1250, from, true);

    private static FareQuote Quote(DateTimeOffset at, long meters = 1500, int seconds = 90) => FareCalculator.Issue(Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), Zone, Category, 4, meters, seconds, false, Tariff(Now.AddDays(-1)), at, TimeSpan.FromMinutes(5));

    private static FareRouteEvidence Evidence(DateTimeOffset at, double latitude = 15.4, double longitude = 44.3) =>
        new(Zone, 1, 10000, Zone, 1, 10000, 1, 15.3, 44.2, latitude, longitude, at);

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 9)]
    [InlineData(3, 4)]
    [InlineData(7, 17)]
    public void ARouteMeasuredAfterTheQuoteIsRefusedToTheLastTick(int issued, int measured)
    {
        var quote = Quote(Now.AddTicks(issued));
        Assert.Throws<InvalidOperationException>(() => quote.BindRouteEvidence(Evidence(Now.AddTicks(measured))));
        Assert.Null(quote.RouteEvidence);
    }

    [Theory]
    [InlineData(7, 7)]
    [InlineData(7, 3)]
    [InlineData(10, 9)]
    public void ARouteMeasuredInTimeIsKeptThoughTheStoredIssueTimeIsRounded(int issued, int measured)
    {
        var quote = Quote(Now.AddTicks(issued));
        quote.BindRouteEvidence(Evidence(Now.AddTicks(measured)));
        Assert.True(quote.RouteEvidence!.CalculatedAt <= quote.IssuedAt);
        Assert.Equal(0, quote.IssuedAt.UtcTicks % 10);
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(1500, 0)]
    public void AVerifiedRouteHasALengthAndADuration(long meters, int seconds)
    {
        var quote = Quote(Now, meters, seconds);
        Assert.Throws<InvalidOperationException>(() => quote.BindRouteEvidence(Evidence(Now)));
        Assert.Null(quote.RouteEvidence);
    }

    [Fact]
    public void ARouteFromAPointToItselfIsNoTripButOneSharedCoordinateIsFine()
    {
        var quote = Quote(Now);
        Assert.Throws<InvalidOperationException>(() => quote.BindRouteEvidence(Evidence(Now, 15.3, 44.2)));
        Assert.Null(quote.RouteEvidence);
        quote.BindRouteEvidence(Evidence(Now, 15.3));
        Assert.NotNull(quote.RouteEvidence);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 10)]
    [InlineData(9, 10)]
    [InlineData(10, 10)]
    public void ATariffNeverStartsBeforeItsTimeWhenStored(int asked, int stored)
    {
        var tariff = Tariff(Now.AddTicks(asked).ToOffset(TimeSpan.FromHours(3)));
        Assert.Equal(Now.AddTicks(stored), tariff.EffectiveFrom);
        Assert.Equal(TimeSpan.Zero, tariff.EffectiveFrom.Offset);
        Assert.False(tariff.IsEffectiveAt(Now.AddTicks(asked - 1)));
        Assert.True(tariff.IsEffectiveAt(Now.AddTicks(asked)));
    }
}
