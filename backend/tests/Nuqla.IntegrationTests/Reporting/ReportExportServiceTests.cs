using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

// Application-boundary tests. These intentionally do not claim database, HTTP or object-storage coverage.
public sealed class ReportExportServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task Create_denies_wrong_role_missing_permission_and_out_of_scope_without_writes()
    {
        var f = new Fixture();
        var denied = await Assert.ThrowsAsync<AppFault>(() => f.Service.CreateAsync(f.Actor("rider"), f.Request, "test-key-12345678", Ct));
        Assert.Equal(403, denied.Status);
        denied = await Assert.ThrowsAsync<AppFault>(() => f.Service.CreateAsync(f.Actor(permissions: []), f.Request, "test-key-12345678", Ct));
        Assert.Equal(403, denied.Status);
        f.Scope.Allowed = false;
        denied = await Assert.ThrowsAsync<AppFault>(() => f.Service.CreateAsync(f.Actor(), f.Request, "test-key-12345678", Ct));
        Assert.Equal(403, denied.Status);
        Assert.Empty(f.Repository.Items);
        Assert.Equal(0, f.Commands.Calls);
    }

    [Fact]
    public async Task Create_validates_format_and_forwards_idempotency_scope()
    {
        var f = new Fixture();
        var fault = await Assert.ThrowsAsync<AppFault>(() => f.Service.CreateAsync(f.Actor(), f.Request with { ExportFormat = "invalid" }, "test-key-12345678", Ct));
        Assert.Equal(400, fault.Status);
        var created = await f.Service.CreateAsync(f.Actor(), f.Request, "test-key-12345678", Ct);
        Assert.Equal("queued", created.Status);
        Assert.Null(created.DownloadUrl);
        Assert.Equal(created.Id, Assert.Single(f.Repository.Items).Id);
        Assert.Equal((f.Owner, "createExport", "test-key-12345678", "report-export:" + f.Owner), f.Commands.Last);
    }

    [Fact]
    public async Task Unconfigured_pdf_is_rejected_without_creating_a_stuck_job()
    {
        var f = new Fixture();
        var fault = await Assert.ThrowsAsync<AppFault>(() => f.Service.CreateAsync(f.Actor(),
            f.Request with { ExportFormat = "pdf" }, "test-key-12345678", Ct));
        Assert.Equal(503, fault.Status);
        Assert.Equal("report_format_unavailable", fault.Code);
        Assert.Empty(f.Repository.Items);
        var configured = new ReportExportService(f.Repository, f.Scope, f.Links, f.Commands,
            f.Clock, new NotCalledRenderer());
        var accepted = await configured.CreateAsync(f.Actor(), f.Request with { ExportFormat = "pdf" },
            "test-key-12345678", Ct);
        Assert.Equal("queued", accepted.Status);
        Assert.Equal("pdf", Assert.Single(f.Repository.Items).Format);
    }

    private sealed class NotCalledRenderer : IPdfReportRenderer
    {
        public Task<ReadOnlyMemory<byte>> RenderAsync(ReportSelection selection, IReadOnlyList<ReportRow> rows,
            int maxBytes, CancellationToken ct) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Get_hides_other_owners_and_never_signs_expired_or_out_of_scope_exports()
    {
        var f = new Fixture();
        var result = await f.Service.CreateAsync(f.Actor(), f.Request, "test-key-12345678", Ct);
        var export = Assert.Single(f.Repository.Items);
        var queued = await f.Service.GetAsync(f.Actor(), result.Id, Ct);
        Assert.Null(queued.DownloadUrl);
        export.Start();
        export.Complete(Now, Now.AddMinutes(5));
        var wrongOwner = f.Actor() with { Id = Guid.NewGuid() };
        var fault = await Assert.ThrowsAsync<AppFault>(() => f.Service.GetAsync(wrongOwner, result.Id, Ct));
        Assert.Equal(404, fault.Status);
        f.Scope.Allowed = false;
        fault = await Assert.ThrowsAsync<AppFault>(() => f.Service.GetAsync(f.Actor(), result.Id, Ct));
        Assert.Equal(403, fault.Status);
        Assert.Equal(0, f.Links.Calls);
        f.Scope.Allowed = true;
        var ready = await f.Service.GetAsync(f.Actor(), result.Id, Ct);
        Assert.Equal("ready", ready.Status);
        Assert.Equal("https://private.example.test/signed", ready.DownloadUrl);
        Assert.Equal(export.ArtifactKey, f.Links.Key);
        Assert.Equal(export.ExpiresAt, f.Links.Expiry);
        f.Clock.Now = Now.AddMinutes(5);
        var expired = await f.Service.GetAsync(f.Actor(), result.Id, Ct);
        Assert.Null(expired.DownloadUrl);
        Assert.Equal(1, f.Links.Calls);
    }

    private sealed class Fixture
    {
        public Guid Owner { get; } = Guid.NewGuid();
        public ReportRequest Request { get; } = new("trips", Now.AddDays(-1), Now, ExportFormat: "csv");
        public RepositoryStub Repository { get; } = new();
        public ScopeStub Scope { get; } = new();
        public LinkStub Links { get; } = new();
        public CommandStub Commands { get; } = new();
        public ClockStub Clock { get; } = new();
        public ReportExportService Service => new(Repository, Scope, Links, Commands, Clock);
        public AuthenticatedActor Actor(string role = "control", IReadOnlyList<string>? permissions = null) =>
            new(Owner, Guid.NewGuid(), role, permissions ?? ["adm-01.createExport", "adm-01.getExport"]);
    }

    private sealed class RepositoryStub : IReportExportRepository
    {
        public List<ReportExport> Items { get; } = [];
        public void Add(ReportExport export) => Items.Add(export);
        // Deliberately ignores owner to verify defense in depth at the application boundary.
        public Task<ReportExport?> FindOwnedAsync(Guid ownerId, Guid id, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(x => x.Id == id));
    }
    private sealed class ScopeStub : IReportScope
    {
        public bool Allowed { get; set; } = true;
        public Task<bool> AllowsAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct) => Task.FromResult(Allowed);
    }
    private sealed class LinkStub : IReportArtifactLinks
    {
        public int Calls { get; private set; }
        public string? Key { get; private set; }
        public DateTimeOffset? Expiry { get; private set; }
        public Task<Uri> CreateReadLinkAsync(string artifactKey, DateTimeOffset expiresAt, CancellationToken ct)
        {
            Calls++; Key = artifactKey; Expiry = expiresAt;
            return Task.FromResult(new Uri("https://private.example.test/signed"));
        }
    }
    private sealed class CommandStub : IIdempotentCommand
    {
        public int Calls { get; private set; }
        public (Guid, string, string, string) Last { get; private set; }
        public Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload, string resourceLock,
            Func<Task<T>> execute, CancellationToken ct)
        {
            Calls++; Last = (actor, operation, key, resourceLock);
            return execute();
        }
    }
    private sealed class ClockStub : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = ReportExportServiceTests.Now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
