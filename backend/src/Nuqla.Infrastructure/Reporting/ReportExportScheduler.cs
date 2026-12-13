using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nuqla.Application.Reporting;

namespace Nuqla.Infrastructure.Reporting;

/// <summary>Explicitly configured opt-in scheduler. Each iteration creates its own
/// scope/context; no production registration until actual authorities and storage
/// have been qualified. The cancellation token reaches the transaction and file write.</summary>
public sealed record ReportExportSchedule(TimeSpan IdleDelay, TimeSpan FailureDelay, TimeSpan JobTimeout)
{
    public void Validate()
    {
        if (IdleDelay < TimeSpan.FromMilliseconds(100) || FailureDelay < IdleDelay ||
            FailureDelay > TimeSpan.FromHours(1) || JobTimeout <= TimeSpan.Zero ||
            JobTimeout > TimeSpan.FromHours(1))
            throw new ArgumentException("Invalid report export schedule.");
    }
}

public sealed class ReportExportScheduler : BackgroundService
{
    private readonly IServiceScopeFactory scopes;
    private readonly ReportExportSchedule schedule;
    private readonly TimeProvider clock;
    private readonly ILogger<ReportExportScheduler> logger;

    public ReportExportScheduler(IServiceScopeFactory scopes, ReportExportSchedule schedule,
        TimeProvider clock, ILogger<ReportExportScheduler> logger)
    {
        schedule.Validate();
        this.scopes = scopes;
        this.schedule = schedule;
        this.clock = clock;
        this.logger = logger;
    }

    private int nextPdf;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay;
            try
            {
                var processed = await RunIterationAsync(stoppingToken);
                delay = processed ? TimeSpan.Zero : schedule.IdleDelay;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception)
            {
                // Do not log report rows, user identifiers, artifact keys or exception
                // messages that might contain private data. Operational telemetry is separate.
                logger.LogWarning("Report export iteration failed; retry delayed.");
                delay = schedule.FailureDelay;
            }

            if (delay > TimeSpan.Zero)
            {
                try { await Task.Delay(delay, clock, stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            }
            else await Task.Yield();
        }
    }

    public async Task<bool> RunIterationAsync(CancellationToken stoppingToken)
    {
        using var timeout = new CancellationTokenSource(schedule.JobTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timeout.Token);
        await using var scope = scopes.CreateAsyncScope();
        var worker = scope.ServiceProvider.GetRequiredService<ReportExportWorker>();
        if (!worker.PdfAvailable) return await worker.RunNextCsvAsync(linked.Token);
        // Alternate first choice between formats so a busy queue cannot starve
        // the other. Each iteration commits at most one job.
        var pdfFirst = (Interlocked.Increment(ref nextPdf) & 1) == 1;
        return pdfFirst
            ? await worker.RunNextPdfAsync(linked.Token) || await worker.RunNextCsvAsync(linked.Token)
            : await worker.RunNextCsvAsync(linked.Token) || await worker.RunNextPdfAsync(linked.Token);
    }
}
