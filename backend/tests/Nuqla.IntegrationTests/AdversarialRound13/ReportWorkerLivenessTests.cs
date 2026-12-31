using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.Reporting;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.AdversarialRound13;

public sealed class ReportWorkerLivenessTests
{
    private sealed class Deletion(string? failedKey) : IPrivateReportArtifactDeletion
    {
        public HashSet<string> Deleted { get; } = [];
        public Task DeleteAsync(string key, CancellationToken ct)
        {
            if (key == failedKey) throw new IOException("simulated per-file storage failure");
            Deleted.Add(key);
            return Task.CompletedTask;
        }
    }

    private static Task Sweep(bool firstFails) => A3World.Run(async w =>
    {
        ReportExport Ready(DateTimeOffset expires)
        {
            var e = new ReportExport(w.First.Id, new("trips", w.Clock.Now.AddDays(-1), w.Clock.Now), "csv");
            e.Start(); e.Complete(expires.AddHours(-1), expires);
            return e;
        }
        var oldest = Ready(w.Clock.Now.AddMinutes(-5));
        var second = Ready(w.Clock.Now.AddMinutes(-4));
        var current = Ready(w.Clock.Now.AddMinutes(5));
        await using (var db = w.Db()) { db.AddRange(oldest, second, current); await db.SaveChangesAsync(); }
        var storage = new Deletion(firstFails ? oldest.ArtifactKey : null);
        for (var i = 0; i < 2; i++)
        {
            await using var db = w.Db();
            var retention = new ReportArtifactRetention(new ExpiredReportArtifacts(db), storage, w.Clock);
            // Per-file failure may be reported, but must not block unrelated
            // expired files on every sweep.
            try { await retention.SweepAsync(10, default); }
            catch (IOException) when (firstFails) { }
        }
        await using var verify = w.Db();
        var rows = await verify.Set<ReportExport>().ToDictionaryAsync(e => e.Id);
        Assert.NotNull(rows[second.Id].ArtifactDeletedAt);
        Assert.Contains(second.ArtifactKey!, storage.Deleted);
        Assert.Null(rows[current.Id].ArtifactDeletedAt);
        Assert.DoesNotContain(current.ArtifactKey!, storage.Deleted);
        Assert.Equal(!firstFails, rows[oldest.Id].ArtifactDeletedAt.HasValue);
    });

    [PostgresFact] public Task SingleBrokenExpiredFileMustNotBlockOtherExpiredFiles() => Sweep(true);
    [PostgresFact] public Task NormalSweepRemovesExpiredFilesOnly() => Sweep(false);

    private sealed class Authority(Guid owner) : IReportExportAuthority
    {
        private readonly Guid session = Guid.NewGuid();
        public Task<AuthenticatedActor?> ResolveAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<AuthenticatedActor?>(new(owner, session, "control", ["adm-01.createExport"]));
    }
    private sealed class Scope : IReportScope
    {
        public Task<bool> AllowsAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct) => Task.FromResult(true);
    }
    private sealed class Rows(bool duplicate) : IReportRows
    {
        public Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor, string operation, ReportSelection selection,
            Guid? after, int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<ReportRow>>(
            [new(Guid.NewGuid(), "test", duplicate ? [new("total", 100, "YER"), new("total", 200, "YER")] : [new("total", 100, "YER")])]);
    }
    private sealed class Store : IPrivateReportArtifacts
    {
        public int Writes { get; private set; }
        public Task WriteAsync(string key, ReadOnlyMemory<byte> content, CancellationToken ct) { Writes++; return Task.CompletedTask; }
    }

    private static Task Worker(bool duplicate) => A3World.Run(async w =>
    {
        var job = new ReportExport(w.First.Id, new("trips", w.Clock.Now.AddHours(-1), w.Clock.Now), "csv");
        await using (var db = w.Db()) { db.Add(job); await db.SaveChangesAsync(); }
        var store = new Store();
        for (var pass = 0; pass < 2; pass++)
        {
            await using var db = w.Db();
            var worker = new ReportExportWorker(new ReportExportQueue(db), new Authority(job.OwnerId), new Scope(), new Rows(duplicate), store, w.Clock);
            try { await worker.RunNextCsvAsync(default); }
            catch (InvalidOperationException) when (duplicate) { }
        }
        await using var verify = w.Db();
        var stored = await verify.Set<ReportExport>().SingleAsync(e => e.Id == job.Id);
        Assert.Equal(duplicate ? ReportExportStatus.Failed : ReportExportStatus.Ready, stored.Status);
        Assert.Equal(duplicate ? 0 : 1, store.Writes);
    });

    [PostgresFact] public Task DuplicateMetricCannotLeavePermanentlyRetryingExport() => Worker(true);
    [PostgresFact] public Task ValidExportCompletesOnceAcrossRepeatedWorkerRuns() => Worker(false);
}
