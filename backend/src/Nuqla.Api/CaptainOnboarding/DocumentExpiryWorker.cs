using Microsoft.EntityFrameworkCore;
using Nuqla.Infrastructure.CaptainOnboarding;
using Npgsql;

namespace Nuqla.Api.CaptainOnboarding;

/// <summary>Tells captains about documents that end soon or have ended.</summary>
internal sealed class DocumentExpiryWorker(IServiceScopeFactory scopes,TimeProvider clock,ILogger<DocumentExpiryWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(5),clock);
        while(await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<DocumentExpiryNotices>().TellAsync(stoppingToken);
            }
            catch(Exception e) when(e is NpgsqlException or TimeoutException or InvalidOperationException{InnerException:NpgsqlException} or DbUpdateException)
            {
                logger.LogWarning("Document expiry notices deferred by a database failure");
            }
            // Anything else is logged and tried again on the next tick.
            catch(Exception e) when(e is not OperationCanceledException||!stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Document expiry notices failed with {Error}; they run again on the next tick",e.GetType().Name);
            }
        }
    }
}
