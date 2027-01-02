using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Api.Composition;

/// <summary>Once an hour, erases the stored answers of requests older than their thirty days, in short steps.</summary>
internal sealed class IdempotencyRetentionWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<IdempotencyRetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var erased = 0; int step;
                do
                {
                    await using var scope = scopes.CreateAsyncScope();
                    erased += step = await scope.ServiceProvider.GetRequiredService<IdempotencyRetention>().EraseExpiredAsync(stoppingToken);
                } while (step == IdempotencyRetention.Step);
                if (erased > 0) logger.LogInformation("Erased {Count} expired stored answers", erased);
            }
            catch (Exception e) when (e is NpgsqlException or TimeoutException or InvalidOperationException { InnerException: NpgsqlException } or DbUpdateException)
            {
                logger.LogWarning("Erasing expired stored answers deferred by a database failure");
            }
            // Anything else is logged and tried again on the next tick: it must not stop the server.
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Erasing expired stored answers failed with {Error}; it runs again on the next tick", e.GetType().Name);
            }
        }
    }
}
