using Nuqla.Application.Dispatch;
using Nuqla.Infrastructure.Dispatch;
using Npgsql;

namespace Nuqla.Api.Dispatch;

/// <summary>Explicitly registered hosted worker. Never runs in default
/// Program. Sequential ticks and scopes; cancellation releases provider
/// requests/transactions. Multiple replicas may safely discover the same
/// work, because actual issuance and expiration share the trip fences.</summary>
public sealed class DispatchCycleWorker(IServiceScopeFactory scopes,TimeProvider clock,
    DispatchCyclePolicy policy,ILogger<DispatchCycleWorker> logger,
    Nuqla.Infrastructure.Monitoring.ServiceHealth? health=null):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        policy.Validate();
        var cursor=new DispatchCycleRunner.Cursor();
        using var timer=new PeriodicTimer(policy.Interval,clock);
        do
        {
            using var budget=new CancellationTokenSource(policy.TickBudget,clock);
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(stoppingToken,budget.Token);
            try
            {
                for(var step=0;step<policy.MaximumStepsPerTick;step++)
                {
                    linked.Token.ThrowIfCancellationRequested();
                    await using var scope=scopes.CreateAsyncScope();
                    var result=await scope.ServiceProvider.GetRequiredService<DispatchCycleRunner>()
                        .RunStepAsync(cursor,linked.Token);
                    cursor=result.Next;
                    if(result.DeferredError is {} error)
                        logger.LogWarning("Dispatch step deferred ({Code})",error);
                    if(result.Wrapped)break;
                }
                health?.Record("booking",true);
            }
            catch(OperationCanceledException) when(budget.IsCancellationRequested&&!stoppingToken.IsCancellationRequested)
            {logger.LogWarning("Dispatch tick reached configured time budget");health?.Record("booking",true);}
            catch(NpgsqlException e) when(e.IsTransient)
            {logger.LogWarning("Dispatch tick deferred by transient database failure");health?.Record("booking",false);}
            catch(TimeoutException)
            {logger.LogWarning("Dispatch tick deferred by timeout");health?.Record("booking",false);}
            // Anything else is logged and tried again on the next tick: one bad trip must not stop the server.
            catch(Exception e) when(e is not OperationCanceledException||!stoppingToken.IsCancellationRequested)
            {logger.LogError("Dispatch tick failed with {Error}; it runs again on the next tick",e.GetType().Name);health?.Record("booking",false);}
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
}

public static class DispatchCycleRegistration
{
    public static IServiceCollection AddVerifiedDispatchWorker(this IServiceCollection services,DispatchCyclePolicy policy)
    {
        policy.Validate();
        if(services.Count(d=>d.ServiceType==typeof(DispatchSweepService))!=1||
            services.Any(d=>d.ServiceType==typeof(DispatchCycleRunner)||d.ServiceType==typeof(DispatchCyclePolicy)||
                d.ImplementationType==typeof(DispatchCycleWorker)))
            throw new InvalidOperationException("Exactly one verified dispatch composition and worker required.");
        services.AddSingleton(policy);
        services.AddScoped<DispatchCycleRunner>();
        services.AddHostedService<DispatchCycleWorker>();
        return services;
    }
}
