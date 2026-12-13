using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nuqla.Application.Support;

namespace Nuqla.Api.Support;

/// <summary>Bounded opt-in polling host. Not enabled by default. Scope-blocked or
/// corrupt publications cannot permanently starve later due publications.</summary>
public sealed record NoticePublicationWorkerOptions(int BatchSize, TimeSpan PollInterval, TimeSpan ItemTimeout)
{
    public void Validate()
    {
        if (BatchSize is < 1 or > 100 || PollInterval < TimeSpan.FromSeconds(1) ||
            PollInterval > TimeSpan.FromMinutes(5) || ItemTimeout < TimeSpan.FromSeconds(1) ||
            ItemTimeout > TimeSpan.FromMinutes(2))
            throw new ArgumentOutOfRangeException(nameof(BatchSize), "Invalid publication worker options.");
    }
}

public sealed class NoticePublicationWorker(IServiceScopeFactory scopes, TimeProvider clock,
    NoticePublicationWorkerOptions options, ILogger<NoticePublicationWorker> logger) : BackgroundService
{
    private Guid? _after;

    // The host invokes one iteration at a time. Each candidate gets a fresh
    // scoped DbContext; a failed transaction cannot contaminate the next item.
    public async Task<int> RunBatchAsync(CancellationToken ct)
    {
        options.Validate();
        IReadOnlyList<Guid> ids;
        await using (var scope = scopes.CreateAsyncScope())
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(options.ItemTimeout);
            ids = await scope.ServiceProvider.GetRequiredService<INoticePublicationQueue>()
                .ReadDueAsync(clock.GetUtcNow(), _after, options.BatchSize, deadline.Token);
        }
        if (ids.Count == 0)
        {
            _after = null;
            return 0;
        }
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(options.ItemTimeout);
                await scope.ServiceProvider.GetRequiredService<NoticePublicationDispatcher>()
                    .DispatchAsync(id, deadline.Token);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                // No publication content, recipient IDs, credentials or provider
                // error body in logs; row remains durable and retries next cycle.
                logger.LogWarning("Support publication attempt failed; retained for retry.");
            }
            _after = id;
        }
        if (ids.Count < options.BatchSize) _after = null;
        return ids.Count;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        options.Validate();
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunBatchAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("Support publication queue unavailable; will retry."); }
            await Task.Delay(options.PollInterval, clock, stoppingToken);
        }
    }
}
