using Nuqla.Domain.Reporting;

namespace Nuqla.UnitTests.Reporting;

public sealed class OperationalMetricsTests
{
    [Fact]
    public void Revenue_uses_collected_amount_and_exact_complementary_shares()
    {
        Assert.Equal((6667,3333), OperationalMetrics.Revenue(new("YER", 500, 100, 400, 5, 100, 200)));
        Assert.Equal((5000,5000), OperationalMetrics.Revenue(new("YER", long.MaxValue, 0, 0, 0, long.MaxValue, long.MaxValue)));
        Assert.Equal((0,0), OperationalMetrics.Revenue(new("YER",0,0,0,0,0,0)));
        Assert.Throws<InvalidOperationException>(() => OperationalMetrics.Revenue(new("",0,0,0,0,0,0)));
        Assert.Throws<InvalidOperationException>(() => OperationalMetrics.Revenue(new("YER",0,0,0,-1,0,0)));
    }

    [Fact]
    public void Payments_use_all_attempts_and_reject_inconsistent_counts()
    {
        Assert.Equal(6000, OperationalMetrics.Payments(new("YER",10,6,1,2,100,1)));
        Assert.Equal(0, OperationalMetrics.Payments(new("YER",0,0,0,0,0,0)));
        Assert.Throws<InvalidOperationException>(() => OperationalMetrics.Payments(new("YER",10,8,2,1,0,0)));
    }

    [Fact]
    public void Captains_average_only_observations_and_preserve_fractional_minutes()
    {
        var result = OperationalMetrics.Captains(new(3,15001,2,1000,1,8.5m,2,121,2));
        Assert.Equal(7501, result.Acceptance);
        Assert.Equal(1000, result.Cancellation);
        Assert.Equal(4.25, result.Rating);
        Assert.Equal(121d/120d, result.OnlineMinutes, 10);
        Assert.Equal((0,0,0d,0d), OperationalMetrics.Captains(new(0,0,0,0,0,0,0,0,0)));
        Assert.Throws<InvalidOperationException>(() => OperationalMetrics.Captains(new(1,10001,1,0,0,0,0,0,0)));
        Assert.Throws<InvalidOperationException>(() => OperationalMetrics.Captains(new(1,0,0,0,0,6,1,0,0)));
    }

    [Fact]
    public void Riders_retention_uses_prior_cohort_not_current_population()
    {
        Assert.Equal((5000,2.5), OperationalMetrics.Riders(new(4,2,6,3,10,1)));
        Assert.Equal((0,0d), OperationalMetrics.Riders(new(0,0,0,0,0,0)));
        Assert.Throws<InvalidOperationException>(() => OperationalMetrics.Riders(new(3,0,1,2,0,0)));
        Assert.Throws<InvalidOperationException>(() => OperationalMetrics.Riders(new(0,0,0,0,1,0)));
    }
}
