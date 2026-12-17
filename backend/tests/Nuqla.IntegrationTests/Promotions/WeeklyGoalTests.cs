using Nuqla.Api.Promotions;
using Nuqla.Application.Finance;

namespace Nuqla.IntegrationTests.Promotions;

public sealed class WeeklyGoalTests
{
    private static readonly CashSettlementWeek Week = new(TimeZoneInfo.FindSystemTimeZoneById("Asia/Aden"), DayOfWeek.Saturday);
    private static readonly DateTimeOffset From = new(2026, 12, 11, 21, 0, 0, TimeSpan.Zero);

    [Fact]
    public void RewardBelongsToOneWholeSettlementWeekThatReachedTheCount()
    {
        var goal = CashWeeklyGoal.Read("80", "500000", Week)!;
        Assert.Equal((From, From.AddDays(7)), goal.Period(From.AddDays(5)));
        Assert.Equal((From, From.AddDays(7)), goal.Period(From));
        Assert.Equal((From.AddDays(-7), From), goal.Period(From.AddTicks(-1)));
        Assert.Equal(500000, goal.Earned(From, From.AddDays(7), 80));
        Assert.Equal(0, goal.Earned(From, From.AddDays(7), 79));
        Assert.Equal(0, goal.Earned(From, From.AddDays(6), 80));
        Assert.Equal(0, goal.Earned(From.AddDays(1), From.AddDays(8), 80));
    }

    [Fact]
    public void GoalIsOffWhenEmptyAndRefusedWhenHalfEntered()
    {
        Assert.Null(CashWeeklyGoal.Read("", null, Week));
        foreach (var (trips, reward) in new[] { ("80", ""), ("", "500000"), ("0", "500000"), ("80", "0"), ("80", "5000.5"), ("x", "1") })
            Assert.Throws<InvalidOperationException>(() => CashWeeklyGoal.Read(trips, reward, Week));
    }

    [Theory]
    [InlineData("http://play.google.com/store/apps/details?id=x")]
    [InlineData("https://play.google.com.evil.test/app")]
    [InlineData("javascript:alert(1)")]
    public void InvitationLinksOnlyToTheOfficialStores(string address) =>
        Assert.Throws<InvalidOperationException>(() => InvitePage.Create(address, null));
}
