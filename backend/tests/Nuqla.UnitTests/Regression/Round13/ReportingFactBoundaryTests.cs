using Nuqla.Domain.Reporting;

namespace Nuqla.UnitTests.Regression.Round13;

public sealed class ReportingFactBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();
    private static ReportSelection Selection() => new("trips", Now, Now.AddDays(1));
    private static TripReportFact Fact(string state, int? pickup = null, long? fare = null, string? currency = null)
        => new(G(), Now, state, G(), G(), "City", G(), G(), pickup, fare, currency);

    // Proposed independent projection invariants: a final fare and actual
    // pickup duration must reflect a lifecycle stage where they can exist.
    [Theory]
    [InlineData("searching")]
    [InlineData("assigned")]
    [InlineData("arriving")]
    [InlineData("arrived")]
    [InlineData("inProgress")]
    public void UnfinishedTripCannotSupplyActualFinalFare(string state)
    {
        Assert.Throws<InvalidOperationException>(() =>
            TripMetricCalculator.Calculate(Selection(), [Fact(state, fare: 1000, currency: "YER")], "YER"));
    }

    [Theory]
    [InlineData("searching")]
    [InlineData("assigned")]
    [InlineData("arriving")]
    public void BeforeArrivalNoActualPickupDurationExists(string state)
    {
        Assert.Throws<InvalidOperationException>(() =>
            TripMetricCalculator.Calculate(Selection(), [Fact(state, pickup: 30)], "YER"));
    }

    [Theory]
    [InlineData("bogus")]
    [InlineData("Completed")]
    [InlineData("completed ")]
    public void UnknownTripStatusFilterMustNotSilentlyProduceEmptyReport(string status)
    {
        var error = Record.Exception(() => {
            var selection = new ReportSelection("trips", Now, Now.AddDays(1), status: status);
            TripMetricCalculator.Calculate(selection, [Fact("completed", 20, 1000, "YER")], "YER");
        });
        Assert.NotNull(error);
        Assert.True(error is ArgumentException or InvalidOperationException);
    }

    [Fact]
    public void CompletedFareWithCurrencyProducesExactAverage()
    {
        var result = TripMetricCalculator.Calculate(Selection(),
            [Fact("completed", 30, 1000, "YER"), Fact("completed", 60, 2000, "YER")], "YER");
        Assert.Equal((2, 2, 45, 1500L), (result.Total, result.Completed, result.AveragePickupSeconds, result.AverageFareMinor));
    }

    [Fact]
    public void MissingPickupIsNotCountedAsZero()
    {
        var result = TripMetricCalculator.Calculate(Selection(), [Fact("completed", 30, 1000, "YER"), Fact("searching")], "YER");
        Assert.Equal(30, result.AveragePickupSeconds);
    }

    [Fact]
    public void ForeignCurrencyCannotEnterActualFareAverage()
    {
        Assert.Throws<InvalidOperationException>(() => TripMetricCalculator.Calculate(Selection(), [Fact("completed", 30, 1000, "USD")], "YER"));
    }

    [Fact]
    public void DuplicateTripCannotInflateCounts()
    {
        var row = Fact("completed", 30, 1000, "YER");
        Assert.Throws<InvalidOperationException>(() => TripMetricCalculator.Calculate(Selection(), [row, row], "YER"));
    }

    [Fact]
    public void AdjacentPeriodsDoNotDoubleCountBoundary()
    {
        var row = Fact("completed", 30, 1000, "YER");
        Assert.Equal(0, TripMetricCalculator.Calculate(new("trips", Now.AddDays(-1), Now), [row], "YER").Total);
        Assert.Equal(1, TripMetricCalculator.Calculate(Selection(), [row], "YER").Total);
    }
}
