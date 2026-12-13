using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nuqla.Application.Reporting;

namespace Nuqla.Infrastructure.Reporting;

public sealed record ReportRetentionSchedule(TimeSpan Interval, TimeSpan SweepTimeout, int BatchSize)
{
    public void Validate()
    {
        if (Interval < TimeSpan.FromSeconds(1) || Interval > TimeSpan.FromDays(1) ||
            SweepTimeout <= TimeSpan.Zero || SweepTimeout > TimeSpan.FromHours(1) ||
            BatchSize is < 1 or > 100)
            throw new ArgumentException("Invalid report retention schedule.");
    }
}

/// <summary>Opt-in, bounded retention loop with a fresh context per sweep.
/// Registration requires explicit storage/retention policy approval.</summary>
public sealed class ReportRetentionScheduler : BackgroundService
{
    private readonly IServiceScopeFactory scopes;
    private readonly ReportRetentionSchedule schedule;
    private readonly TimeProvider clock;
    private readonly ILogger<ReportRetentionScheduler> logger;

    public ReportRetentionScheduler(IServiceScopeFactory scopes, ReportRetentionSchedule schedule,
        TimeProvider clock, ILogger<ReportRetentionScheduler> logger)
    {
        schedule.Validate();
        this.scopes = scopes;
        this.schedule = schedule;
        this.clock = clock;
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await SweepOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("Report retention sweep failed; retry delayed."); }
            try { await Task.Delay(schedule.Interval, clock, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    public async Task<int> SweepOnceAsync(CancellationToken stoppingToken)
    {
        using var timeout = new CancellationTokenSource(schedule.SweepTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timeout.Token);
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ReportArtifactRetention>()
            .SweepAsync(schedule.BatchSize, linked.Token);
    }
}
