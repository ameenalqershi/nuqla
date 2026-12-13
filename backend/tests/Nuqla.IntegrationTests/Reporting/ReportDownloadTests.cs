using System.Text;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class ReportDownloadTests
{
    private static readonly DateTimeOffset Now = new(2026,12,13,4,0,0,TimeSpan.Zero);
    [Fact]
    public async Task Real_private_file_is_read_only_by_current_owner_with_scope_and_unexpired_job()
    {
        var root = Path.Combine(Path.GetTempPath(), "nuqla-report-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var job = new ReportExport(Guid.NewGuid(), new("trips", Now, Now.AddDays(1)), "csv");
            job.Start(); job.Complete(Now, Now.AddMinutes(5));
            var store = new PrivateFileReportArtifacts(root);
            await store.WriteAsync(job.ArtifactKey!, Encoding.UTF8.GetBytes("private"), default);
            var ports = new Ports(job);
            var clock = new Clock();
            var service = new ReportDownloadService(ports, ports, store, clock);
            var actor = new AuthenticatedActor(job.OwnerId, Guid.NewGuid(), "control", ["adm-01.getExport"]);
            var file = await service.OpenAsync(actor, job.Id, default);
            await using (file.Content)
            using (var reader = new StreamReader(file.Content))
                Assert.Equal("private", await reader.ReadToEndAsync());
            Assert.Equal("text/csv; charset=utf-8", file.ContentType);
            Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() =>
                service.OpenAsync(actor with { Id = Guid.NewGuid() }, job.Id, default))).Status);
            Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
                service.OpenAsync(actor with { SessionId = Guid.Empty }, job.Id, default))).Status);
            ports.Allowed = false;
            Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.OpenAsync(actor, job.Id, default))).Status);
            ports.Allowed = true;
            clock.Value = Now.AddMinutes(5);
            Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => service.OpenAsync(actor, job.Id, default))).Status);
            Assert.Null(await store.OpenAsync($"report-exports/{job.OwnerId:N}/{Guid.NewGuid():N}.csv", default));
            await Assert.ThrowsAsync<ArgumentException>(() => store.OpenAsync("../escape.csv", default));
            if (!OperatingSystem.IsWindows())
            {
                var alias = $"report-exports/{job.OwnerId:N}/{Guid.NewGuid():N}.csv";
                File.CreateSymbolicLink(Path.Combine(root, alias), Path.Combine(root, job.ArtifactKey!));
                await Assert.ThrowsAsync<IOException>(() => store.OpenAsync(alias, default));
            }
        }
        finally { Directory.Delete(root, recursive:true); }
    }
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Value { get; set; } = Now;
        public override DateTimeOffset GetUtcNow() => Value;
    }
    private sealed class Ports(ReportExport job) : IReportExportRepository, IReportScope
    {
        public bool Allowed { get; set; } = true;
        public void Add(ReportExport export) => throw new NotSupportedException();
        // Deliberately ignores owner: application must reject the wrong owner.
        public Task<ReportExport?> FindOwnedAsync(Guid ownerId, Guid id, CancellationToken ct) =>
            Task.FromResult<ReportExport?>(id == job.Id ? job : null);
        public Task<bool> AllowsAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct) => Task.FromResult(Allowed);
    }
}
