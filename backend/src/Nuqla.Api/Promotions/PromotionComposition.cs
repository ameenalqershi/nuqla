using Nuqla.Api.Http;
using Nuqla.Api.Pricing;
using Nuqla.Contracts.V1;
using Npgsql;
using Nuqla.Application.Administration;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Promotions;

namespace Nuqla.Api.Promotions;

/// <summary>Offers, coupons, invitations and the weekly goal. The company bears every
/// discount and reward: both are deducted from the captain's weekly commission.</summary>
public static class PromotionComposition
{
    /// <summary>Call before AddCashTripBooking, which then accepts coupons.</summary>
    public static void AddPromotions(this IServiceCollection services, IConfiguration section, bool workers)
    {
        var perRider = section.GetValue<int?>("MaximumUsesPerRider") ?? 0;
        if (perRider is < 1 or > 1000) throw new InvalidOperationException("Promotions:MaximumUsesPerRider must be 1 to 1000.");
        var total = section["MaximumUses"] is { Length: > 0 } ? section.GetValue<int>("MaximumUses") : (int?)null;
        services.AddPromotionCatalog(new PromotionQuotaPolicy(total, perRider));
        services.AddScoped<IRiderCouponTripFactsSource, RiderCouponTripFactsSource>();
        services.AddPricingCouponIntegration(DiscountRounding.Down);
        ReferralSharePolicy share;
        try { share = new(section["InviteUrl"] ?? ""); }
        catch (ArgumentException e) { throw new InvalidOperationException("Promotions:InviteUrl must be https://<domain>/invite/.", e); }
        services.AddSingleton(share);
        services.AddSingleton(InvitePage.Create(section["AndroidAppUrl"], section["AppleAppUrl"]));
        services.AddScoped(s => new ReferralProfileStore(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<IReferralProfileStore>(s => s.GetRequiredService<ReferralProfileStore>());
        services.AddScoped<IReferralIdentitySource>(s => new ReferralIdentitySource(s.GetRequiredService<NuqlaDbContext>()));
        services.AddScoped<ReferralProvisioningParticipant>();
        services.AddScoped<IReferralReader, RiderInvitationReader>();
        services.AddScoped<ReferralReadService>();
        services.AddScoped<IReferralAttributionRepository>(s => s.GetRequiredService<ReferralProfileStore>());
        services.AddScoped(s => new ReferralSignupParticipant(s.GetRequiredService<IReferralAttributionRepository>(), s.GetRequiredService<IReferralIdentitySource>(),
            s.GetRequiredService<TimeProvider>(), TimeSpan.FromDays(s.GetRequiredService<InvitationTerms>().JoinDays)));
        services.AddSingleton(InvitationTerms.Initial);
        services.AddScoped<InvitationService>();
        if (workers) services.AddHostedService<InvitationWorker>();
        services.AddScoped<IIncentiveReader, WeeklyGoalReader>();
        services.AddScoped<IncentiveReadService>();
    }

    public static void MapPromotions(this IEndpointRouteBuilder app)
    {
        app.MapPromotionOperations("listPromotions", "createPromotion", "updatePromotion", "checkCoupon", "getReferral", "listIncentives");
        app.MapPost("/api/v1/referral/redemptions", async (HttpContext c, System.Text.Json.JsonElement body, InvitationService s, CancellationToken ct) =>
            Results.Ok(await s.RedeemAsync(PromotionEndpoints.Actor(c), RequestContracts.Decode<ReferralRedemption>(body), ct))).ForOperation("redeemReferral");
        // The code is not looked up: the page is the same for everyone and reveals nothing.
        app.MapGet("/invite/{code}", (HttpContext c, InvitePage page) => page.Write(c)).AllowAnonymous().ExcludeFromDescription();
    }
}

internal sealed class InvitationWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<InvitationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<InvitationService>().RewardAsync(stoppingToken);
            }
            catch (Exception e) when (e is NpgsqlException or TimeoutException or InvalidOperationException { InnerException: NpgsqlException } or Microsoft.EntityFrameworkCore.DbUpdateException)
            {
                logger.LogWarning("Invitation rewards deferred by a database failure");
            }
            // Anything else is logged and tried again on the next tick: one bad record must not stop the server.
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Invitation rewards failed with {Error}; it runs again on the next tick", e.GetType().Name);
            }
        }
    }
}
