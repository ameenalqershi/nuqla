using System.Security.Claims;
using System.Text.Json;
using Npgsql;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Profiles;

namespace Nuqla.Api.Profiles;

public static class AccountPrivacyEndpoints
{
    public static void AddAccountPrivacy(this IServiceCollection services, bool workers)
    {
        services.AddScoped<AccountPrivacyService>();
        if (workers) services.AddHostedService<AccountErasureWorker>();
    }

    public static void MapAccountPrivacy(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/me/deletion/challenge", async (HttpContext c, AccountPrivacyService s, CancellationToken ct) =>
            Results.Ok(await s.ChallengeDeletionAsync(Actor(c), Key(c), ct))).ForOperation("requestDeletionChallenge").RequireRateLimiting("authentication");
        app.MapPost("/api/v1/me/deletion", async (HttpContext c, JsonElement body, AccountPrivacyService s, CancellationToken ct) =>
            Results.Ok(await s.DeleteAsync(Actor(c), RequestContracts.Decode<AccountDeletionRequest>(body), Key(c), ct)))
            .ForOperation("requestDeletion").RequireRateLimiting("authentication");
        app.MapPost("/api/v1/me/phone-change/challenge", async (HttpContext c, JsonElement body, AccountPrivacyService s, CancellationToken ct) =>
            Results.Ok(await s.ChallengePhoneAsync(Actor(c), RequestContracts.Decode<PhoneChangeRequest>(body), Key(c), ct)))
            .ForOperation("requestPhoneChange").RequireRateLimiting("authentication");
        app.MapPost("/api/v1/me/phone-change/confirm", async (HttpContext c, JsonElement body, AccountPrivacyService s, CancellationToken ct) =>
            c.Versioned(await s.ConfirmPhoneAsync(Actor(c), RequestContracts.Decode<PhoneChangeConfirmation>(body), c.Version(), Key(c), ct)))
            .ForOperation("confirmPhoneChange").RequireRateLimiting("authentication");
    }

    private static string Key(HttpContext c) => c.Request.Headers["Idempotency-Key"].ToString();
    private static AuthenticatedActor Actor(HttpContext c) => new(c.ActorId(), Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!, []);
}

internal sealed class AccountErasureWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<AccountErasureWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var count = await scope.ServiceProvider.GetRequiredService<AccountPrivacyService>().EraseDueAsync(stoppingToken);
                if (count > 0) logger.LogInformation("Erased {Count} deleted accounts", count);
            }
            catch (Exception e) when (e is NpgsqlException or TimeoutException or InvalidOperationException { InnerException: NpgsqlException } or Microsoft.EntityFrameworkCore.DbUpdateException)
            {
                logger.LogWarning("Account erasure deferred by a database failure");
            }
            // Anything else is logged and tried again on the next tick: one bad record must not stop the server.
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Account erasure failed with {Error}; it runs again on the next tick", e.GetType().Name);
            }
        }
    }
}
