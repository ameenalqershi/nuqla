using Nuqla.Application.Fleet;

namespace Nuqla.Api.Fleet;

public sealed record FleetHomewardExpirySchedule(TimeSpan Interval, TimeSpan PageTimeout, int BatchSize)
{
    public void Validate()
    {
        if (Interval < TimeSpan.FromSeconds(1) || Interval > TimeSpan.FromDays(1) ||
            PageTimeout <= TimeSpan.Zero || PageTimeout > TimeSpan.FromHours(1) ||
            BatchSize is < 1 or > 100)
            throw new ArgumentException("Invalid homeward expiry schedule.");
    }
}

/// <summary>One bounded page per interval, a fresh scope per page, and no
/// destination/captain identifiers in logs. The cursor advances only after
/// a successful page. A restarted host begins a new sweep.</summary>
public sealed class FleetHomewardExpiryScheduler : BackgroundService
{
    private readonly IServiceScopeFactory scopes;
    private readonly FleetHomewardExpirySchedule schedule;
    private readonly TimeProvider clock;
    private readonly ILogger<FleetHomewardExpiryScheduler> logger;

    public FleetHomewardExpiryScheduler(IServiceScopeFactory scopes, FleetHomewardExpirySchedule schedule,
        TimeProvider clock, ILogger<FleetHomewardExpiryScheduler> logger)
    {
        schedule.Validate();
        this.scopes = scopes;
        this.schedule = schedule;
        this.clock = clock;
        this.logger = logger;
    }

    public async Task<HomewardExpiryPage> RunPageAsync(Guid? cursor, CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource(schedule.PageTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FleetHomewardExpiryBatch>()
            .RunAsync(cursor, schedule.BatchSize, linked.Token);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Guid? cursor = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { cursor = (await RunPageAsync(cursor, stoppingToken)).NextCursor; }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("Homeward expiry page failed; retry delayed."); }
            try { await Task.Delay(schedule.Interval, clock, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}

public static class FleetMaintenanceRegistration
{
    /// <summary>Call only after approving the explicit cleanup schedule and
    /// configuring the scoped fleet store and unit of work. No implicit defaults.</summary>
    public static IServiceCollection AddFleetHomewardExpiryMaintenance(this IServiceCollection services,
        FleetHomewardExpirySchedule schedule)
    {
        schedule.Validate();
        services.AddSingleton(schedule);
        services.AddScoped<FleetHomewardExpiryBatch>();
        services.AddHostedService<FleetHomewardExpiryScheduler>();
        return services;
    }
}
