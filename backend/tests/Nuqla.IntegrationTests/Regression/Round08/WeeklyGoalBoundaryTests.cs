using Nuqla.Application.Finance;

namespace Nuqla.IntegrationTests.Regression.Round08;

public sealed class WeeklyGoalBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 100)]
    [InlineData(-1, 100)]
    [InlineData(1, -100)]
    [InlineData(1, 0)]
    public void DirectlyConstructedGoalCannotAwardInvalidRewardOrTarget(int trips, long reward)
    {
        var week = new CashSettlementWeek(TimeZoneInfo.Utc, DayOfWeek.Monday);
        Assert.ThrowsAny<ArgumentException>(() =>
        {
            var goal = new CashWeeklyGoal(trips, reward, week);
            var period = goal.Period(Now);
            _ = goal.Earned(period.From, period.To, 1);
        });
    }

    [Theory]
    [InlineData(1, 1, 500)]
    [InlineData(2, 1, 0)]
    [InlineData(2, 2, 500)]
    public void WeeklyGoalRewardsOnlyTheWholeEligibleWeek(int target, int completed, long expected)
    {
        var goal = new CashWeeklyGoal(target, 500, new(TimeZoneInfo.Utc, DayOfWeek.Monday));
        var period = goal.Period(Now);
        Assert.Equal(expected, goal.Earned(period.From, period.To, completed));
        Assert.Equal(0L, goal.Earned(period.From.AddSeconds(1), period.To, completed));
    }

}
