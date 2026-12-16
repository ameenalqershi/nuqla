using Nuqla.Application.Common;
using Nuqla.Application.Fleet;

namespace Nuqla.Api.Fleet;

public sealed record FleetEligibilityReconciliationSchedule(TimeSpan Interval, TimeSpan PageTimeout, int BatchSize)
{
    public void Validate()
    {
        if (Interval < TimeSpan.FromSeconds(1) || Interval > TimeSpan.FromDays(1) ||
            PageTimeout <= TimeSpan.Zero || PageTimeout > TimeSpan.FromHours(1) ||
            BatchSize is < 1 or > 100)
            throw new ArgumentException("Invalid eligibility reconciliation schedule.");
    }
}

/// <summary>Opt-in bounded maintenance. A fresh scope and timeout per page;
/// retries retain their cursor, and restarts begin a new sweep. Never logs
/// captain identities or approval evidence.</summary>
public sealed class FleetEligibilityReconciliationScheduler(
    IServiceScopeFactory scopes, FleetEligibilityReconciliationSchedule schedule,
    TimeProvider clock, ILogger<FleetEligibilityReconciliationScheduler> logger) : BackgroundService
{
    public async Task<EligibilityReconciliationPage> RunPageAsync(Guid? cursor, CancellationToken ct)
    {
        schedule.Validate();
        using var timeout = new CancellationTokenSource(schedule.PageTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FleetEligibilityReconciliationBatch>()
            .RunAsync(cursor, schedule.BatchSize, linked.Token);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        schedule.Validate();
        Guid? cursor = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { cursor = (await RunPageAsync(cursor, stoppingToken)).NextCursor; }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("Fleet eligibility reconciliation page failed; retry delayed."); }
            try { await Task.Delay(schedule.Interval, clock, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}

public static class FleetEligibilityMaintenanceRegistration
{
    /// <summary>Requires verified fleet composition, scoped unit of work, and
    /// an explicitly approved schedule. Does not install approval evidence.</summary>
    public static IServiceCollection AddFleetEligibilityMaintenance(this IServiceCollection services,
        FleetEligibilityReconciliationSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(schedule);
        schedule.Validate();
        foreach (var required in new[] { typeof(IFleetDutyStore), typeof(FleetDispatchService), typeof(IUnitOfWork) })
        {
            var matches = services.Where(d => d.ServiceType == required).ToArray();
            if (matches.Length != 1 || matches[0].IsKeyedService || matches[0].Lifetime != ServiceLifetime.Scoped)
                throw new InvalidOperationException($"Exactly one scoped {required.Name} is required.");
        }
        var clocks = services.Where(d => d.ServiceType == typeof(TimeProvider)).ToArray();
        if (clocks.Length != 1 || clocks[0].IsKeyedService)
            throw new InvalidOperationException("Exactly one TimeProvider is required.");
        if (services.Any(d => d.ServiceType == typeof(FleetEligibilityReconciliationSchedule) ||
            d.ServiceType == typeof(FleetEligibilityReconciliationBatch) ||
            d.ServiceType == typeof(FleetEligibilityReconciliationScheduler) ||
            (!d.IsKeyedService && d.ImplementationType == typeof(FleetEligibilityReconciliationScheduler))))
            throw new InvalidOperationException("Eligibility reconciliation maintenance already configured.");
        services.AddSingleton(schedule);
        services.AddScoped<FleetEligibilityReconciliationBatch>();
        services.AddHostedService<FleetEligibilityReconciliationScheduler>();
        return services;
    }
}
