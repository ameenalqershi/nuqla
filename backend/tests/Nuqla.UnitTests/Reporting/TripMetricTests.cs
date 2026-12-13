using Nuqla.Domain.Reporting;

namespace Nuqla.UnitTests.Reporting;

public sealed class TripMetricTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
    private static readonly Guid City = Guid.NewGuid();
    private static TripReportFact Fact(string status, int? seconds = null, long? fare = null) =>
        new(Guid.NewGuid(), Now, status, null, City, "City", null, null, seconds, fare, fare.HasValue ? "SAR" : null);
    private static ReportSelection Selection() => new("trips", Now, Now.AddDays(1), cityId: City);

    [Fact]
    public void Calculates_actual_observations_excludes_other_filters_and_half_open_end()
    {
        var rows = new[] { Fact("completed", 11, 101), Fact("completed", 12, 102), Fact("cancelled"),
            Fact("noShow"), Fact("completed", 999, 999) with { BookedAt = Now.AddDays(1) },
            Fact("completed", 999, 999) with { CityId = Guid.NewGuid() } };
        var m = TripMetricCalculator.Calculate(Selection(), rows, "SAR");
        Assert.Equal(new TripMetrics(4, 2, 5000, 1, 2500, 12, 102, "SAR", "City"), m);
    }

    [Fact]
    public void Empty_and_missing_observations_follow_contract_without_divide_by_zero()
    {
        var empty = TripMetricCalculator.Calculate(Selection(), [], "SAR");
        Assert.Equal(new TripMetrics(0, 0, 0, 0, 0, 0, 0, "SAR", null), empty);
        var m = TripMetricCalculator.Calculate(Selection(), [Fact("completed", null, 200), Fact("completed", 10)], "SAR");
        Assert.Equal(10, m.AveragePickupSeconds);
        Assert.Equal(200, m.AverageFareMinor);
    }

    [Fact]
    public void Rejects_duplicates_invalid_observations_and_mixed_currency()
    {
        var row = Fact("completed", 12, 100);
        Assert.Throws<InvalidOperationException>(() => TripMetricCalculator.Calculate(Selection(), [row, row], "SAR"));
        Assert.Throws<InvalidOperationException>(() => TripMetricCalculator.Calculate(Selection(), [row with { Currency = "USD" }], "SAR"));
        Assert.Throws<InvalidOperationException>(() => TripMetricCalculator.Calculate(Selection(), [row with { PickupSeconds = -1 }], "SAR"));
        Assert.Throws<ArgumentException>(() => TripMetricCalculator.Calculate(Selection(), [row], ""));
    }

    [Fact]
    public void Rates_round_to_basis_points_and_minor_units_do_not_overflow_sum()
    {
        var m = TripMetricCalculator.Calculate(Selection(), [Fact("completed", 1, long.MaxValue),
            Fact("completed", 1, long.MaxValue), Fact("cancelled")], "SAR");
        Assert.Equal(6667, m.CompletedBasisPoints);
        Assert.Equal(3333, m.CancelledBasisPoints);
        Assert.Equal(long.MaxValue, m.AverageFareMinor);
    }
}
