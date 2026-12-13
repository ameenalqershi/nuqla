using Nuqla.Domain.Reporting;

namespace Nuqla.UnitTests.Reporting;

public sealed class ReportExportTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
    private static ReportSelection Selection() => new("trips", Now.AddDays(-1), Now);

    [Theory]
    [InlineData("trips")]
    [InlineData("revenue")]
    [InlineData("captains")]
    [InlineData("riders")]
    [InlineData("payments")]
    [InlineData("audit")]
    public void Selection_accepts_contract_kinds_and_normalizes_utc(string kind)
    {
        var selection = new ReportSelection(kind, Now.ToOffset(TimeSpan.FromHours(3)), Now.AddDays(1));
        Assert.Equal(TimeSpan.Zero, selection.From.Offset);
        Assert.True(selection.Includes(Now));
        Assert.False(selection.Includes(Now.AddDays(1)));
    }

    [Fact]
    public void Invalid_filters_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => new ReportSelection("unknown", Now, Now.AddDays(1)));
        Assert.Throws<ArgumentException>(() => new ReportSelection("trips", Now, Now));
        Assert.Throws<ArgumentException>(() => new ReportSelection("trips", Now, Now.AddDays(-1)));
        Assert.Throws<ArgumentException>(() => new ReportSelection("trips", Now, Now.AddDays(1), cityId: Guid.Empty));
        Assert.Throws<ArgumentException>(() => new ReportSelection("trips", Now, Now.AddDays(1), status: "\n"));
    }

    [Fact]
    public void Export_is_downloadable_only_by_owner_before_expiry()
    {
        var owner = Guid.NewGuid();
        var export = new ReportExport(owner, Selection(), "csv");
        Assert.False(export.CanDownload(owner, Now));
        export.Start();
        Assert.False(export.CanDownload(owner, Now));
        export.Complete(Now, Now.AddMinutes(5));
        Assert.Equal(ReportExportStatus.Ready, export.Status);
        Assert.Equal($"report-exports/{owner:N}/{export.Id:N}.csv", export.ArtifactKey);
        Assert.True(export.CanDownload(owner, Now.AddMinutes(4)));
        Assert.False(export.CanDownload(Guid.NewGuid(), Now));
        Assert.False(export.CanDownload(owner, Now.AddMinutes(5)));
        Assert.Throws<InvalidOperationException>(export.Start);
        Assert.Throws<InvalidOperationException>(export.Fail);
    }

    [Fact]
    public void Invalid_transitions_do_not_mutate_state()
    {
        var export = new ReportExport(Guid.NewGuid(), Selection(), "pdf");
        Assert.Throws<InvalidOperationException>(() => export.Complete(Now, Now.AddMinutes(1)));
        export.Start();
        Assert.Throws<ArgumentException>(() => export.Complete(Now, Now));
        Assert.Equal(ReportExportStatus.Running, export.Status);
        Assert.Null(export.ArtifactKey);
        export.Fail();
        Assert.Equal(ReportExportStatus.Failed, export.Status);
        Assert.False(export.CanDownload(export.OwnerId, Now));
        Assert.Throws<InvalidOperationException>(() => export.Complete(Now, Now.AddMinutes(1)));
    }

    [Fact]
    public void Unknown_format_or_missing_owner_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new ReportExport(Guid.Empty, Selection(), "csv"));
        Assert.Throws<ArgumentException>(() => new ReportExport(Guid.NewGuid(), Selection(), "exe"));
    }
}
