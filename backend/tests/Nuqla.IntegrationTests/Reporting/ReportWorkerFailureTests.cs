using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

/// <summary>One bad file or one bad job must end by itself and never hold up the others.</summary>
public sealed class ReportWorkerFailureTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 5, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_whole_batch_of_undeletable_files_does_not_keep_the_files_after_it()
    {
        var files = Enumerable.Range(0, 7).Select(i => Expired(Now.AddMinutes(i - 10))).ToArray();
        // With two files a batch, the three oldest fail: more than one whole batch.
        var shelf = new Shelf(files, files[..3].Select(f => f.ArtifactKey!));
        var retention = new ReportArtifactRetention(shelf, shelf, new Clock());
        for (var sweep = 0; sweep < 4; sweep++)
            Assert.IsType<UnauthorizedAccessException>((await Assert.ThrowsAsync<IOException>(() => retention.SweepAsync(2, default))).InnerException);
        Assert.Equal(files[3..].Select(f => f.Id).Order(), shelf.Marked.Order());

        // Once the storage works again the kept files are cleaned too, and nothing is reported.
        shelf.Broken.Clear();
        Assert.Equal(2, await retention.SweepAsync(2, default));
        Assert.Equal(1, await retention.SweepAsync(2, default));
        Assert.Equal(0, await retention.SweepAsync(2, default));
        Assert.Equal(7, shelf.Marked.Count);
    }

    [Fact]
    public async Task A_storage_that_is_down_is_not_tried_without_end_and_a_stopped_sweep_stops()
    {
        var files = Enumerable.Range(0, 60).Select(i => Expired(Now.AddMinutes(i - 100))).ToArray();
        var shelf = new Shelf(files, files.Select(f => f.ArtifactKey!));
        await Assert.ThrowsAsync<IOException>(() => new ReportArtifactRetention(shelf, shelf, new Clock()).SweepAsync(2, default));
        Assert.Equal(20, shelf.Tries);
        using var stop = new CancellationTokenSource();
        shelf.OnTry = stop.Cancel;
        await Assert.ThrowsAnyAsync<Exception>(() => new ReportArtifactRetention(shelf, shelf, new Clock()).SweepAsync(2, stop.Token));
        Assert.Equal(21, shelf.Tries);
        Assert.Empty(shelf.Marked);
    }

    [Theory]
    [InlineData("csv", "duplicate"), InlineData("pdf", "duplicate"), InlineData("csv", "refused"), InlineData("pdf", "renderer"), InlineData("csv", "moved")]
    public async Task A_job_that_can_never_succeed_ends_as_failed_without_a_file(string format, string fault)
    {
        var bench = new Bench(new(Guid.NewGuid(), new("trips", Now, Now.AddDays(1)), format), fault);
        Assert.True(await (format == "csv" ? bench.Worker.RunNextCsvAsync(default) : bench.Worker.RunNextPdfAsync(default)));
        Assert.Equal((ReportExportStatus.Failed, true, 0), (bench.Export.Status, bench.Committed, bench.Writes));
    }

    [Theory]
    [InlineData("csv", "database"), InlineData("csv", "unavailable")]
    public async Task A_passing_failure_is_left_for_another_try(string format, string fault)
    {
        var bench = new Bench(new(Guid.NewGuid(), new("trips", Now, Now.AddDays(1)), format), fault);
        await Assert.ThrowsAnyAsync<Exception>(() => bench.Worker.RunNextCsvAsync(default));
        Assert.Equal((false, 0), (bench.Committed, bench.Writes));
    }

    [Fact]
    public async Task The_same_name_in_two_units_is_not_a_contradiction_and_the_city_is_kept()
    {
        var bench = new Bench(new(Guid.NewGuid(), new("trips", Now, Now.AddDays(1)), "csv"), "none");
        Assert.True(await bench.Worker.RunNextCsvAsync(default));
        Assert.Equal((ReportExportStatus.Ready, bench.City, 1), (bench.Export.Status, bench.Export.CityId, bench.Writes));
    }

    private static ReportExport Expired(DateTimeOffset at)
    {
        var export = new ReportExport(Guid.NewGuid(), new("trips", Now.AddDays(-1), Now), "csv");
        export.Start(); export.Complete(at.AddHours(-1), at);
        return export;
    }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }

    private sealed class Shelf(ReportExport[] files, IEnumerable<string> broken) : IExpiredReportArtifacts, IPrivateReportArtifactDeletion
    {
        public HashSet<string> Broken { get; } = [.. broken];
        public HashSet<Guid> Marked { get; } = [];
        public int Tries { get; private set; }
        public Action? OnTry { get; set; }
        public Task<IReadOnlyList<ReportExport>> ReadExpiredAsync(DateTimeOffset cutoff, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ReportExport>>(files.Where(f => !Marked.Contains(f.Id)).Take(take).ToArray());
        public Task<bool> MarkDeletedAsync(Guid id, DateTimeOffset cutoff, CancellationToken ct) => Task.FromResult(Marked.Add(id));
        public Task DeleteAsync(string key, CancellationToken ct)
        {
            Tries++; OnTry?.Invoke();
            return Broken.Contains(key) ? throw new UnauthorizedAccessException("test") : Task.CompletedTask;
        }
    }

    private sealed class Bench : IReportExportQueue, IReportExportWork, IReportExportAuthority, IReportScope, IReportRows, IPrivateReportArtifacts, IPdfReportRenderer
    {
        private readonly string fault;
        private readonly Guid session = Guid.NewGuid();
        private int asked;
        public Bench(ReportExport export, string fault)
        { Export = export; this.fault = fault; Worker = new(this, this, this, this, this, new Clock(), this); }
        public ReportExportWorker Worker { get; }
        public ReportExport Export { get; }
        public Guid? City { get; private set; } = Guid.NewGuid();
        public bool Committed { get; private set; }
        public int Writes { get; private set; }
        public Task<IReportExportWork?> ClaimNextAsync(string format, CancellationToken ct) { Export.Start(); return Task.FromResult<IReportExportWork?>(this); }
        public Task CommitAsync(CancellationToken ct) { Committed = true; return Task.CompletedTask; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task<AuthenticatedActor?> ResolveAsync(Guid ownerId, CancellationToken ct) =>
            Task.FromResult<AuthenticatedActor?>(new(ownerId, session, "control", ["adm-01.createExport"]));
        public Task<bool> AllowsAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct) => Task.FromResult(true);
        public Task<Guid?> ReachAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct) =>
            Task.FromResult(fault == "moved" && ++asked > 1 ? Guid.NewGuid() : City);
        public Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor, string operation, ReportSelection selection, Guid? after, int take, CancellationToken ct) => fault switch
        {
            "refused" => throw AppFault.Forbidden(),
            "unavailable" => throw new AppFault(503, "test", "test"),
            "database" => throw new InvalidOperationException("transient"),
            _ => Task.FromResult<IReadOnlyList<ReportRow>>([new(Guid.NewGuid(), "row", [new("total", 1, "a"), new("total", 2, fault == "duplicate" ? "a" : "b")])]),
        };
        public Task<ReadOnlyMemory<byte>> RenderAsync(ReportSelection selection, IReadOnlyList<ReportRow> rows, int maxBytes, CancellationToken ct) =>
            fault == "renderer" ? throw new NotSupportedException("layout") : Task.FromResult<ReadOnlyMemory<byte>>("%PDF-1.7\n%%EOF"u8.ToArray());
        public Task WriteAsync(string key, ReadOnlyMemory<byte> content, CancellationToken ct) { Writes++; return Task.CompletedTask; }
    }
}
