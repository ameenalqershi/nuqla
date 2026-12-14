using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class ReportExportSchedulerTests
{
    private static readonly ReportExportSchedule Schedule = new(TimeSpan.FromMilliseconds(100),
        TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(5));

    [Fact]
    public async Task Each_iteration_has_a_fresh_scope_and_releases_it_on_failure()
    {
        var state = new State();
        await using var services = Build(state);
        using var scheduler = Create(services);
        Assert.False(await scheduler.RunIterationAsync(default));
        Assert.False(await scheduler.RunIterationAsync(default));
        Assert.Equal(2, state.Created);
        Assert.Equal(2, state.Disposed);
        state.Fail = true;
        await Assert.ThrowsAsync<IOException>(() => scheduler.RunIterationAsync(default));
        Assert.Equal(3, state.Created);
        Assert.Equal(3, state.Disposed);
    }

    [Fact]
    public async Task Host_loop_recovers_from_failure_and_cancellation_releases_scope()
    {
        var state = new State { Fail = true, BlockAfterFailure = true };
        await using var services = Build(state);
        using var scheduler = Create(services);
        await scheduler.StartAsync(default);
        try
        {
            await state.Blocked.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(state.Created >= 2);
        }
        finally
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await scheduler.StopAsync(timeout.Token);
        }
        Assert.Equal(state.Created, state.Disposed);
    }

    [Fact]
    public async Task Iteration_deadline_cancels_claim_and_releases_scope()
    {
        var state = new State { AlwaysBlock = true };
        await using var services = Build(state);
        using var scheduler = new ReportExportScheduler(services.GetRequiredService<IServiceScopeFactory>(),
            Schedule with { JobTimeout = TimeSpan.FromMilliseconds(100) }, TimeProvider.System,
            NullLogger<ReportExportScheduler>.Instance);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scheduler.RunIterationAsync(default));
        Assert.Equal(1, state.Created);
        Assert.Equal(1, state.Disposed);
        Assert.Throws<ArgumentException>(() => (Schedule with { IdleDelay = TimeSpan.Zero }).Validate());
    }

    [Fact]
    public async Task Optional_pdf_renderer_alternates_first_choice_and_keeps_csv_available()
    {
        var state = new State();
        await using var services = Build(state, pdf: true);
        using var scheduler = Create(services);
        Assert.False(await scheduler.RunIterationAsync(default));
        Assert.False(await scheduler.RunIterationAsync(default));
        Assert.Equal(new[]{"pdf","csv","csv","pdf"},state.Formats);
        Assert.Equal(2,state.Disposed);
    }

    private sealed class NoRender : IPdfReportRenderer
    {
        public Task<ReadOnlyMemory<byte>> RenderAsync(ReportSelection selection, IReadOnlyList<ReportRow> rows,
            int maxBytes, CancellationToken ct) => throw new NotSupportedException();
    }

    private static ServiceProvider Build(State state, bool pdf = false)
    {
        var services = new ServiceCollection();
        services.AddSingleton(state);
        services.AddScoped<IReportExportQueue, Queue>();
        services.AddSingleton<IReportExportAuthority, NoWork>();
        services.AddSingleton<IReportScope, NoWork>();
        services.AddSingleton<IReportRows, NoWork>();
        services.AddSingleton<IPrivateReportArtifacts, NoWork>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ReportExportWorker>();
        if (pdf) services.AddSingleton<IPdfReportRenderer,NoRender>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }
    private static ReportExportScheduler Create(IServiceProvider p) =>
        new(p.GetRequiredService<IServiceScopeFactory>(), Schedule, TimeProvider.System,
            NullLogger<ReportExportScheduler>.Instance);

    private sealed class State
    {
        public List<string> Formats { get; } = [];
        public int Created;
        public int Disposed;
        public bool Fail;
        public bool BlockAfterFailure;
        public bool AlwaysBlock;
        public TaskCompletionSource Blocked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Queue : IReportExportQueue, IAsyncDisposable
    {
        private readonly State state;
        public Queue(State state) { this.state = state; Interlocked.Increment(ref state.Created); }
        public async Task<IReportExportWork?> ClaimNextAsync(string format, CancellationToken ct)
        {
            Assert.Contains(format,new[]{"csv","pdf"});
            state.Formats.Add(format);
            if (state.Fail)
            {
                if (state.BlockAfterFailure) state.Fail = false;
                throw new IOException("test failure");
            }
            if (state.AlwaysBlock || state.BlockAfterFailure)
            {
                state.Blocked.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            }
            return null;
        }
        public ValueTask DisposeAsync() { Interlocked.Increment(ref state.Disposed); return ValueTask.CompletedTask; }
    }
    private sealed class NoWork : IReportExportAuthority, IReportScope, IReportRows, IPrivateReportArtifacts
    {
        public Task<AuthenticatedActor?> ResolveAsync(Guid ownerId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> AllowsAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor, string operation, ReportSelection selection, Guid? after, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task WriteAsync(string key, ReadOnlyMemory<byte> content, CancellationToken ct) => throw new NotSupportedException();
    }
}
