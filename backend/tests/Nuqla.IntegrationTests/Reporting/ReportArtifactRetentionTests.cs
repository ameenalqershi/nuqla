using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Nuqla.Application.Reporting;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class ReportArtifactRetentionTests
{
    private static readonly DateTimeOffset Now = new(2026,12,13,5,0,0,TimeSpan.Zero);

    [Fact]
    public async Task Sweep_deletes_only_expired_artifacts_and_preserves_unexpired_and_unknown_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "nuqla-retention-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var old = Ready(Now.AddMinutes(-1));
            var current = Ready(Now.AddMinutes(1));
            var unknown = Ready(Now.AddMinutes(-1));
            var store = new PrivateFileReportArtifacts(root);
            foreach (var export in new[] { old,current,unknown })
                await store.WriteAsync(export.ArtifactKey!, Encoding.UTF8.GetBytes("private"), default);
            var repo = new Repository(old);
            var services = new ServiceCollection();
            services.AddSingleton<IExpiredReportArtifacts>(repo);
            services.AddSingleton<IPrivateReportArtifactDeletion>(store);
            services.AddSingleton<TimeProvider>(new Clock());
            services.AddScoped<ReportArtifactRetention>();
            await using var provider = services.BuildServiceProvider();
            using var scheduler = new ReportRetentionScheduler(provider.GetRequiredService<IServiceScopeFactory>(),
                new(TimeSpan.FromMinutes(1),TimeSpan.FromSeconds(5),10),new Clock(),
                NullLogger<ReportRetentionScheduler>.Instance);
            Assert.Equal(1,await scheduler.SweepOnceAsync(default));
            Assert.Null(await store.OpenAsync(old.ArtifactKey!,default));
            await using var live = await store.OpenAsync(current.ArtifactKey!,default);
            await using var other = await store.OpenAsync(unknown.ArtifactKey!,default);
            Assert.NotNull(live);
            Assert.NotNull(other);
            Assert.Equal(0,await scheduler.SweepOnceAsync(default));
            Assert.Equal(Now,repo.Cutoff);
            Assert.Throws<ArgumentException>(() => new ReportRetentionSchedule(TimeSpan.Zero,TimeSpan.FromSeconds(5),10).Validate());
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public async Task Invalid_candidate_prevents_any_deletion_and_failed_delete_is_not_marked()
    {
        var expired = Ready(Now.AddMinutes(-1));
        var active = Ready(Now.AddMinutes(1));
        var repo = new Repository(expired,active);
        var store = new Deletion();
        var retention = new ReportArtifactRetention(repo,store,new Clock());
        await Assert.ThrowsAsync<InvalidOperationException>(()=>retention.SweepAsync(10,default));
        Assert.Equal(0,store.Calls);
        Assert.Empty(repo.Marked);
        repo = new Repository(expired);
        retention = new ReportArtifactRetention(repo,store,new Clock());
        store.Fail = true;
        await Assert.ThrowsAsync<IOException>(()=>retention.SweepAsync(10,default));
        Assert.Empty(repo.Marked);
        store.Fail = false;
        Assert.Equal(1,await retention.SweepAsync(10,default));
        Assert.Contains(expired.Id,repo.Marked);
    }

    [Fact]
    public async Task Missing_artifact_is_idempotent_after_interrupted_sweep()
    {
        var root = Path.Combine(Path.GetTempPath(),"nuqla-retention-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var expired = Ready(Now);
            var repo = new Repository(expired);
            var store = new PrivateFileReportArtifacts(root);
            var retention = new ReportArtifactRetention(repo,store,new Clock());
            Assert.Equal(1,await retention.SweepAsync(10,default));
            Assert.Equal(0,await retention.SweepAsync(10,default));
            await Assert.ThrowsAsync<ArgumentException>(()=>store.DeleteAsync("../foreign.csv",default));
        }
        finally {Directory.Delete(root,true);}
    }

    private static ReportExport Ready(DateTimeOffset expires)
    {
        var export = new ReportExport(Guid.NewGuid(),new("trips",Now.AddDays(-1),Now),"csv");
        export.Start(); export.Complete(Now.AddHours(-1),expires);
        return export;
    }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow()=>Now; }
    private sealed class Repository(params ReportExport[] items) : IExpiredReportArtifacts
    {
        public HashSet<Guid> Marked {get;} = [];
        public DateTimeOffset Cutoff {get;private set;}
        public Task<IReadOnlyList<ReportExport>> ReadExpiredAsync(DateTimeOffset cutoff,int take,CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ReportExport>>(items.Where(x=>!Marked.Contains(x.Id)).Take(take).ToArray());
        public Task<bool> MarkDeletedAsync(Guid id,DateTimeOffset cutoff,CancellationToken ct)
        { Cutoff=cutoff;return Task.FromResult(Marked.Add(id)); }
    }
    private sealed class Deletion : IPrivateReportArtifactDeletion
    {
        public int Calls {get;private set;}
        public bool Fail {get;set;}
        public Task DeleteAsync(string key,CancellationToken ct)
        { Calls++;if(Fail)throw new IOException("test");return Task.CompletedTask; }
    }
}
