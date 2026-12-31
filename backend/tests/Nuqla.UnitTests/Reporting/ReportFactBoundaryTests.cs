using Nuqla.Domain.Reporting;

namespace Nuqla.UnitTests.Reporting;

public sealed class ReportFactBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static ReportSelection Selection(string? status = null, string kind = "trips") => new(kind, Now, Now.AddDays(1), status: status);
    private static TripMetrics Of(string state, int? pickup = null, long? fare = null) => TripMetricCalculator.Calculate(Selection(),
        [new(Guid.NewGuid(), Now, state, Guid.NewGuid(), Guid.NewGuid(), "City", Guid.NewGuid(), Guid.NewGuid(), pickup, fare, fare is null ? null : "YER")], "YER");

    [Theory]
    [InlineData("searching"), InlineData("assigned"), InlineData("arriving"), InlineData("arrived"), InlineData("inProgress"), InlineData("cancelled"), InlineData("noShow")]
    public void Only_a_completed_trip_has_a_final_fare(string state)
    {
        Assert.Throws<InvalidOperationException>(() => Of(state, fare: 1000));
        Assert.Throws<InvalidOperationException>(() => Of(state, fare: 0));
        Assert.Equal(0, Of(state).AverageFareMinor);
        Assert.Equal(1000, Of("completed", 30, 1000).AverageFareMinor);
    }

    [Theory]
    [InlineData("searching", false), InlineData("assigned", false), InlineData("arriving", false), InlineData("arrived", true)]
    [InlineData("inProgress", true), InlineData("completed", true), InlineData("cancelled", true), InlineData("noShow", true)]
    public void A_pickup_time_exists_only_after_the_captain_arrived(string state, bool arrived)
    {
        if (arrived) Assert.Equal(30, Of(state, pickup: 30).AveragePickupSeconds);
        else Assert.Throws<InvalidOperationException>(() => Of(state, pickup: 30));
        Assert.Equal(0, Of(state).AveragePickupSeconds);
    }

    [Theory]
    [InlineData("bogus"), InlineData("Completed"), InlineData("completed "), InlineData("COMPLETED"), InlineData("5"), InlineData(""), InlineData("completed,cancelled")]
    public void An_unknown_status_filter_is_refused_for_every_report(string status)
    {
        foreach (var kind in new[] { "trips", "revenue", "payments", "captains", "riders", "audit" })
            Assert.Throws<ArgumentException>(() => Selection(status, kind));
    }

    [Theory]
    [InlineData("searching"), InlineData("assigned"), InlineData("arriving"), InlineData("arrived"), InlineData("inProgress"), InlineData("completed"), InlineData("cancelled"), InlineData("noShow")]
    public void Every_state_of_the_contract_is_a_filter(string status)
    {
        Assert.Equal(status, Selection(status).Status);
        Assert.Equal(1, TripMetricCalculator.Calculate(Selection(status), [new(Guid.NewGuid(), Now, status, null, null, null, null, null, null, null, null)], "YER").Total);
    }

    [Fact]
    public void A_finished_file_remembers_the_city_of_its_rows()
    {
        static ReportExport Running(Guid? asked)
        {
            var export = new ReportExport(Guid.NewGuid(), new("trips", Now, Now.AddDays(1), cityId: asked), "csv");
            export.Start();
            return export;
        }
        var city = Guid.NewGuid();
        var narrowed = Running(null); narrowed.Complete(Now, Now.AddHours(1), city);
        var asked = Running(city); asked.Complete(Now, Now.AddHours(1));
        var all = Running(null); all.Complete(Now, Now.AddHours(1));
        Assert.Equal((city, city, (Guid?)null), (narrowed.CityId!.Value, asked.CityId!.Value, all.CityId));

        var wrong = Running(city);
        Assert.Throws<ArgumentException>(() => wrong.Complete(Now, Now.AddHours(1), Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => Running(null).Complete(Now, Now.AddHours(1), Guid.Empty));
        Assert.Equal((ReportExportStatus.Running, (Guid?)null, (string?)null), (wrong.Status, wrong.CityId, wrong.ArtifactKey));
        Assert.Throws<InvalidOperationException>(() => all.Complete(Now, Now.AddHours(1), city));
    }
}
