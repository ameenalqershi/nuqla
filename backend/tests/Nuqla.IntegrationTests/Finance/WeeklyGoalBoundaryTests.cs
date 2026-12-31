using Nuqla.Application.Finance;

namespace Nuqla.IntegrationTests.Finance;

/// <summary>A weekly goal cannot exist with a target everyone meets or a reward that takes money.</summary>
public sealed class WeeklyGoalBoundaryTests
{
    private static readonly CashSettlementWeek Week = new(TimeZoneInfo.Utc, DayOfWeek.Saturday);

    [Theory]
    [InlineData(0, 500)]
    [InlineData(-1, 500)]
    [InlineData(int.MinValue, 500)]
    [InlineData(10_001, 500)]
    [InlineData(80, 0)]
    [InlineData(80, -500)]
    [InlineData(80, long.MinValue)]
    [InlineData(80, 100_000_001)]
    public void InvalidGoalIsRefusedWhenItIsCreatedOrCopied(int trips, long reward)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CashWeeklyGoal(trips, reward, Week));
        var goal = new CashWeeklyGoal(80, 500, Week);
        Assert.Throws<ArgumentOutOfRangeException>(() => goal with { Trips = trips, RewardMinor = reward });
    }

    [Fact]
    public void GoalNeedsAWeekAndKeepsItsLimits()
    {
        Assert.Throws<ArgumentNullException>(() => new CashWeeklyGoal(1, 1, null!));
        var most = new CashWeeklyGoal(10_000, 100_000_000, Week);
        Assert.Equal((10_000, 100_000_000L, Week), (most.Trips, most.RewardMinor, most.Week));
        Assert.Equal(most, CashWeeklyGoal.Read("10000", "100000000", Week));
    }
}
