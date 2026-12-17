using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Geography;

namespace Nuqla.UnitTests.Dispatch;

public sealed class HomewardRuleTests
{
    [Theory]
    [InlineData(15.45, true)]  // half of the way
    [InlineData(15.40, false)] // a third of the way
    [InlineData(15.50, true)]
    [InlineData(15.30, false)] // the other way
    public void ATripMustCoverHalfOfTheWay(double latitude, bool suits) =>
        Assert.Equal(suits, HomewardRule.Suits(new(15.35, 44.2), new(15.5499, 44.2), new(latitude, 44.2)));

    [Fact]
    public void ATripThatEndsNearHomeAlwaysSuits() =>
        Assert.True(HomewardRule.Suits(new(15.35, 44.2), new(15.351, 44.2), new(15.36, 44.2)));
}
