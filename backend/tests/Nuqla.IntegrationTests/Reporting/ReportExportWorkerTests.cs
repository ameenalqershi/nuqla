using System.Text;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class ReportExportWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
    private static ReportExport Job(string format = "csv") => new(Guid.NewGuid(), new("trips", Now, Now.AddDays(1)), format);

    [Fact]
    public async Task Generates_real_csv_with_formula_neutralization_and_private_atomic_file()
    {
        var job = Job();
        var root = Path.Combine(Path.GetTempPath(), "nuqla-report-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var work = new Work(job);
            var auth = new Authority(job.OwnerId);
            var rows = new Rows();
            var store = new PrivateFileReportArtifacts(root);
            var worker = new ReportExportWorker(new Queue(work), auth, new Scope(), rows, store, new Clock());
            Assert.True(await worker.RunNextCsvAsync(default));
            Assert.True(work.Committed);
            Assert.Equal(ReportExportStatus.Ready, job.Status);
            Assert.Equal(Now.AddHours(1), job.ExpiresAt);
            Assert.Equal(2, auth.Calls);
            Assert.Equal("createExport", rows.LastOperation);
            var path = Path.Combine(root, job.ArtifactKey!);
            var csv = await File.ReadAllTextAsync(path);
            Assert.Equal([0xEF, 0xBB, 0xBF], (await File.ReadAllBytesAsync(path))[..3]);
            Assert.Equal(2, csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
            Assert.Contains("\"'  =1+1\"", csv);
            Assert.Contains("\"'@quote\"\"key (unit)\"", csv);
            Assert.EndsWith(",12.5", csv.TrimEnd());
            Assert.Single(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
            await store.WriteAsync(job.ArtifactKey!, Encoding.UTF8.GetBytes("replacement"), default);
            Assert.Equal("replacement", await File.ReadAllTextAsync(path));
            await Assert.ThrowsAsync<ArgumentException>(() => store.WriteAsync("../escape.csv", new byte[1], default));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task Revoked_or_wrong_owner_authority_never_publishes_artifact()
    {
        foreach (var wrongOwner in new[] { false, true })
        {
            var job = Job();
            var work = new Work(job);
            var auth = new Authority(wrongOwner ? Guid.NewGuid() : job.OwnerId) { RevokeAfterFirst = true };
            var store = new Store();
            var rows = new Rows();
            var worker = new ReportExportWorker(new Queue(work), auth, new Scope(), rows, store, new Clock());
            Assert.True(await worker.RunNextCsvAsync(default));
            Assert.True(work.Committed);
            Assert.Equal(ReportExportStatus.Failed, job.Status);
            Assert.Equal(0, store.Calls);
            Assert.Equal(wrongOwner ? 0 : 1, rows.Calls);
        }
    }

    [Fact]
    public async Task Query_permission_does_not_grant_export_or_read_rows()
    {
        var job = Job();
        var work = new Work(job);
        var rows = new Rows();
        var store = new Store();
        var worker = new ReportExportWorker(new Queue(work), new Authority(job.OwnerId) { QueryOnly = true },
            new Scope(), rows, store, new Clock());
        Assert.True(await worker.RunNextCsvAsync(default));
        Assert.Equal(ReportExportStatus.Failed, job.Status);
        Assert.Equal(0, rows.Calls);
        Assert.Equal(0, store.Calls);
    }

    [Fact]
    public async Task Failed_artifact_write_does_not_commit_and_disposes_claim()
    {
        var job = Job();
        var work = new Work(job);
        var store = new Store { Fail = true };
        var worker = new ReportExportWorker(new Queue(work), new Authority(job.OwnerId), new Scope(), new Rows(), store, new Clock());
        await Assert.ThrowsAsync<IOException>(() => worker.RunNextCsvAsync(default));
        Assert.False(work.Committed);
        Assert.True(work.Disposed);
    }

    [Fact]
    public async Task Pdf_requires_explicit_renderer_and_only_publishes_acceptable_envelope()
    {
        var job = Job("pdf");
        var work = new Work(job);
        var store = new Store();
        var withoutRenderer = new ReportExportWorker(new Queue(work), new Authority(job.OwnerId),
            new Scope(), new Rows(), store, new Clock());
        Assert.False(withoutRenderer.PdfAvailable);
        Assert.False(await withoutRenderer.RunNextPdfAsync(default));
        Assert.Equal(ReportExportStatus.Queued, job.Status);

        // This stub checks the port boundary, NOT PDF parsing or Arabic rendering.
        var renderer = new Renderer("%PDF-1.7\n%%EOF"u8.ToArray());
        var worker = new ReportExportWorker(new Queue(work), new Authority(job.OwnerId),
            new Scope(), new Rows(), store, new Clock(), renderer);
        Assert.True(worker.PdfAvailable);
        Assert.True(await worker.RunNextPdfAsync(default));
        Assert.Equal(ReportExportStatus.Ready, job.Status);
        Assert.EndsWith(".pdf", job.ArtifactKey);
        Assert.Equal(1, renderer.Calls);
        Assert.Equal(1, store.Calls);
        Assert.True(work.Committed);

        var invalid = Job("pdf");
        var invalidWork = new Work(invalid);
        var bad = new ReportExportWorker(new Queue(invalidWork), new Authority(invalid.OwnerId),
            new Scope(), new Rows(), store, new Clock(), new Renderer("not a pdf"u8.ToArray()));
        Assert.True(await bad.RunNextPdfAsync(default));
        Assert.Equal(ReportExportStatus.Failed, invalid.Status);
        Assert.Equal(1, store.Calls);
        Assert.True(invalidWork.Committed);
    }

    [Fact]
    public async Task Replacement_session_and_oversized_source_never_publish()
    {
        var job = Job();
        var work = new Work(job);
        var store = new Store();
        var worker = new ReportExportWorker(new Queue(work),
            new Authority(job.OwnerId) { ReplaceSession = true }, new Scope(), new Rows(), store, new Clock());
        Assert.True(await worker.RunNextCsvAsync(default));
        Assert.Equal(ReportExportStatus.Failed, job.Status);
        Assert.True(work.Committed);
        Assert.Equal(0, store.Calls);

        var oversized = Job();
        var oversizedWork = new Work(oversized);
        var tooLarge = new ReportExportWorker(new Queue(oversizedWork), new Authority(oversized.OwnerId),
            new Scope(), new OversizedRows(), store, new Clock());
        Assert.True(await tooLarge.RunNextCsvAsync(default));
        Assert.Equal(ReportExportStatus.Failed, oversized.Status);
        Assert.True(oversizedWork.Committed);
        Assert.Equal(0, store.Calls);
    }

    private sealed class Renderer(byte[] bytes) : IPdfReportRenderer
    {
        public int Calls { get; private set; }
        public Task<ReadOnlyMemory<byte>> RenderAsync(ReportSelection selection, IReadOnlyList<ReportRow> rows,
            int maxBytes, CancellationToken ct)
        {
            Calls++;
            Assert.Equal("trips", selection.Kind);
            Assert.Equal(ReportExportWorker.MaxBytes, maxBytes);
            Assert.Equal("  =1+1", Assert.Single(rows).Label);
            return Task.FromResult<ReadOnlyMemory<byte>>(bytes);
        }
    }

    private sealed class OversizedRows : IReportRows
    {
        public Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor, string operation, ReportSelection selection,
            Guid? after, int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<ReportRow>>(
            [new(Guid.NewGuid(),new string('x',ReportExportWorker.MaxCellChars+1),[])]);
    }

    private sealed class Work(ReportExport job) : IReportExportWork
    {
        public ReportExport Export => job;
        public bool Committed { get; private set; }
        public bool Disposed { get; private set; }
        public Task CommitAsync(CancellationToken ct) { Committed = true; return Task.CompletedTask; }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }
    private sealed class Queue(Work work) : IReportExportQueue
    {
        public Task<IReportExportWork?> ClaimNextAsync(string format, CancellationToken ct)
        {
            Assert.Equal(work.Export.Format, format);
            work.Export.Start();
            return Task.FromResult<IReportExportWork?>(work);
        }
    }
    private sealed class Authority(Guid owner) : IReportExportAuthority
    {
        public int Calls { get; private set; }
        public bool RevokeAfterFirst { get; init; }
        public bool ReplaceSession { get; init; }
        public bool QueryOnly { get; init; }
        private readonly Guid session = Guid.NewGuid();
        public Task<AuthenticatedActor?> ResolveAsync(Guid ownerId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult<AuthenticatedActor?>(RevokeAfterFirst && Calls > 1 ? null :
                new(owner, ReplaceSession && Calls > 1 ? Guid.NewGuid() : session, "control", [QueryOnly ? "adm-01.queryReport" : "adm-01.createExport"]));
        }
    }
    private sealed class Scope : IReportScope
    {
        public Task<bool> AllowsAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct) => Task.FromResult(true);
    }
    private sealed class Rows : IReportRows
    {
        public int Calls { get; private set; }
        public string? LastOperation { get; private set; }
        public Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor, string operation, ReportSelection selection, Guid? after, int take, CancellationToken ct)
        {
            Calls++;
            LastOperation = operation;
            Assert.Equal("createExport", operation);
            return Task.FromResult<IReadOnlyList<ReportRow>>([new(Guid.NewGuid(), "  =1+1", [new("@quote\"key", 12.5, "unit")])]);
        }
    }
    private sealed class Store : IPrivateReportArtifacts
    {
        public int Calls { get; private set; }
        public bool Fail { get; init; }
        public Task WriteAsync(string key, ReadOnlyMemory<byte> content, CancellationToken ct)
        { Calls++; return Fail ? Task.FromException(new IOException("storage failed")) : Task.CompletedTask; }
    }
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
