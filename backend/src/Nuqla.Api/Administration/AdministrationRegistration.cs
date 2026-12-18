using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Api.Http;
using Nuqla.Application.Administration;
using Nuqla.Application.Finance;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Administration;
using static Nuqla.Api.CaptainOnboarding.CaptainDocumentRegistration;

namespace Nuqla.Api.Administration;

public static class AdministrationRegistration
{
    public static void AddServiceSettings(this IServiceCollection services, IConfiguration c)
    {
        var channels = CashCollectionChannels.Read(k => c["CashFinance:Collection:" + k]).Items;
        string Text(string key) => c[key]?.Trim() ?? "";
        services.AddSingleton(new ConfiguredSettings(new Dictionary<string, string>
        {
            [ServiceSettings.SupportPhone] = Text("Support:Phone"),
            [ServiceSettings.Demand] = Text("CashCycle:DemandLowBelowBasisPoints") + ":" + Text("CashCycle:DemandHighAtBasisPoints"),
            [ServiceSettings.TripsPerCaptain] = Text("Reporting:TripsPerCaptainPerHour"),
            [ServiceSettings.WeeklyGoal] = Text("CashFinance:WeeklyGoal:Trips") is { Length: > 0 } trips ? trips + ":" + Text("CashFinance:WeeklyGoal:RewardMinor") : "",
            [ServiceSettings.Transfer] = ServiceSettings.Of(ServiceSettings.Transfer, channels.FirstOrDefault(x => x.Method == "transfer")),
            [ServiceSettings.Wallet] = ServiceSettings.Of(ServiceSettings.Wallet, channels.FirstOrDefault(x => x.Method == "wallet")),
            [ServiceSettings.Office] = ServiceSettings.Of(ServiceSettings.Office, channels.FirstOrDefault(x => x.Method == "office")),
        }));
        services.AddScoped<IServiceSettings, ServiceSettingsStore>();
        services.AddScoped<ServiceSettingsService>();
    }

    public static void AddRiskReviews(this IServiceCollection services, IConfigurationSection c, bool workers)
    {
        T Required<T>(string key) where T : struct => c.GetValue<T?>(key) ?? throw new InvalidOperationException("Missing required configuration: Risk:" + key);
        var policy = new RiskPolicy(Required<int>("FailedTopUps"), Required<int>("DuplicateMinutes"), Required<int>("QuickTransferMinutes"), Required<int>("QuickTransferPercent"),
            Required<long>("MinimumMinor"), Required<int>("WithdrawalMultiple"), Required<int>("PairTripsPerDay"));
        policy.Validate();
        services.AddSingleton(policy);
        services.AddScoped<RiskDetector>();
        services.AddScoped<RiskReviewService>();
        if (workers) services.AddHostedService<RiskWorker>();
    }

    public static void MapServiceSettings(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/settings", async (HttpContext c, string? cursor, int? limit, ServiceSettingsService s, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct));
        }).ForOperation("listSettings");
        app.MapPut("/api/v1/settings/{key}", async (HttpContext c, string key, JsonElement body, ServiceSettingsService s, CancellationToken ct) =>
        {
            var setting = await s.UpdateAsync(Actor(c), key, RequestContracts.Decode<SettingInput>(body), c.Version(), ct);
            c.Response.Headers.ETag = $"\"{setting.Version}\"";
            return Results.Ok(setting);
        }).ForOperation("updateSetting");
    }

    public static void MapRiskReviews(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/fraud-reviews", async (HttpContext c, string? cursor, int? limit, RiskReviewService s, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct));
        }).ForOperation("listFraudReviews");
        app.MapGet("/api/v1/fraud-reviews/{id:guid}", async (HttpContext c, Guid id, RiskReviewService s, CancellationToken ct) => Versioned(c, await s.GetAsync(Actor(c), id, ct))).ForOperation("getFraudReview");
        app.MapPost("/api/v1/fraud-reviews/{id:guid}/decision", async (HttpContext c, Guid id, JsonElement body, RiskReviewService s, CancellationToken ct) =>
            Versioned(c, await s.DecideAsync(Actor(c), id, RequestContracts.Decode<Decision>(body), c.Version(), c.Request.Headers["Idempotency-Key"].ToString(), ct))).ForOperation("decideFraudReview");
    }

    private static IResult Versioned(HttpContext c, FraudReview review)
    {
        c.Response.Headers.ETag = $"\"{review.Version}\""; c.Response.Headers.CacheControl = "no-store";
        return Results.Ok(review);
    }
}

internal sealed class RiskWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<RiskWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<RiskDetector>().ScanAsync(stoppingToken);
            }
            catch (Exception e) when (e is NpgsqlException or TimeoutException or InvalidOperationException { InnerException: NpgsqlException } or DbUpdateException)
            {
                logger.LogWarning("Risk scan deferred by a database failure");
            }
            // Anything else is logged and tried again on the next tick: one bad record must not stop the server.
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Risk scan failed with {Error}; it runs again on the next tick", e.GetType().Name);
            }
        }
    }
}
