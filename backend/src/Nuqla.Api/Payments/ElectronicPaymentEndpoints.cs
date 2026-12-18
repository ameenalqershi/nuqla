using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Api.Http;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Payments;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Wallets;

namespace Nuqla.Api.Payments;

public static class ElectronicPaymentEndpoints
{
    /// <summary>Only the trial provider exists today. A contracted one is a new IPaymentGateway and one more case here.</summary>
    public static void AddElectronicPayments(this IServiceCollection services, IConfigurationSection c, bool workers)
    {
        var policy = new ElectronicPaymentPolicy(Required<long>(c, "MinimumMinor"), Required<long>(c, "MaximumMinor"), TimeSpan.FromSeconds(Required<int>(c, "QuoteLifetimeSeconds")));
        policy.Validate();
        services.AddSingleton(policy);
        switch (c["Provider"])
        {
            case "Sandbox":
                var delay = Required<int>(c, "SandboxDelaySeconds");
                if (delay is < 0 or > 300) throw new InvalidOperationException("Payments:SandboxDelaySeconds must be between 0 and 300.");
                services.AddSingleton<IPaymentGateway>(s => new SandboxPaymentGateway(s.GetRequiredService<TimeProvider>(), TimeSpan.FromSeconds(delay)));
                break;
            default: throw new InvalidOperationException("Payments:Provider must name a supported provider.");
        }
        services.AddScoped<WalletBook>();
        services.AddScoped<PaymentSettlement>();
        services.AddScoped<RiderPaymentService>();
        services.AddScoped<IAutoTipStore>(s => s.GetRequiredService<RiderPaymentService>());
        services.AddScoped<CaptainPayoutService>();
        services.AddScoped<PaymentOperationsService>();
        if (workers) services.AddHostedService<PaymentSettlementWorker>();
    }

    public static void MapElectronicPayments(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/payment-providers/available", async (HttpContext c, string? cursor, int? limit, RiderPaymentService s, CancellationToken ct) => Results.Ok(await s.ProvidersAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listAvailablePaymentProviders");
        app.MapPost("/api/v1/wallet/top-up-quotes", async (HttpContext c, JsonElement body, RiderPaymentService s, CancellationToken ct) => Results.Ok(await s.QuoteTopUpAsync(Actor(c), RequestContracts.Decode<TopUpQuoteRequest>(body), ct))).ForOperation("quoteTopUp");
        app.MapPost("/api/v1/wallet/top-ups", async (HttpContext c, JsonElement body, RiderPaymentService s, CancellationToken ct) => Versioned(c, await s.TopUpAsync(Actor(c), RequestContracts.Decode<TopUpRequest>(body), Key(c), ct), p => p.Version)).ForOperation("createTopUp");
        app.MapPost("/api/v1/wallet/transfer-quotes", async (HttpContext c, JsonElement body, RiderPaymentService s, CancellationToken ct) => Results.Ok(await s.QuoteTransferAsync(Actor(c), RequestContracts.Decode<TransferQuoteRequest>(body), ct))).ForOperation("quoteTransfer");
        app.MapPost("/api/v1/wallet/transfers", async (HttpContext c, JsonElement body, RiderPaymentService s, CancellationToken ct) => Results.Ok(await s.TransferAsync(Actor(c), RequestContracts.Decode<TransferRequest>(body), Key(c), ct))).ForOperation("transferFunds");
        app.MapPost("/api/v1/payments", async (HttpContext c, JsonElement body, RiderPaymentService s, CancellationToken ct) => Versioned(c, await s.PayAsync(Actor(c), RequestContracts.Decode<PaymentRequest>(body), Key(c), ct), p => p.Version)).ForOperation("createPayment");
        app.MapPost("/api/v1/tips", async (HttpContext c, JsonElement body, RiderPaymentService s, CancellationToken ct) => Versioned(c, await s.TipAsync(Actor(c), RequestContracts.Decode<TipRequest>(body), Key(c), ct), p => p.Version)).ForOperation("createTip");
        app.MapGet("/api/v1/payments", async (HttpContext c, string? cursor, int? limit, RiderPaymentService s, CancellationToken ct) => Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listPayments");
        app.MapGet("/api/v1/payments/{id:guid}", async (HttpContext c, Guid id, RiderPaymentService s, CancellationToken ct) => Versioned(c, await s.GetAsync(Actor(c), id, ct), p => p.Version)).ForOperation("getPayment");
        app.MapGet("/api/v1/payments/{id:guid}/receipt", async (HttpContext c, Guid id, RiderPaymentService s, CancellationToken ct) => Results.Ok(await s.ReceiptAsync(Actor(c), id, ct))).ForOperation("getPaymentReceipt");

        app.MapGet("/api/v1/payout-methods", async (HttpContext c, string? cursor, int? limit, CaptainPayoutService s, CancellationToken ct) => Results.Ok(await s.AccountsAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listPayoutMethods");
        app.MapPost("/api/v1/payout-methods", async (HttpContext c, JsonElement body, CaptainPayoutService s, CancellationToken ct) => Results.Ok(await s.AddAccountAsync(Actor(c), RequestContracts.Decode<PayoutMethodInput>(body), Key(c), ct))).ForOperation("createPayoutMethod");
        app.MapPut("/api/v1/payout-methods/{id:guid}", async (HttpContext c, Guid id, JsonElement body, CaptainPayoutService s, CancellationToken ct) => Versioned(c, await s.UpdateAccountAsync(Actor(c), id, RequestContracts.Decode<PayoutMethodInput>(body), c.Version(), ct), a => a.Version ?? 1)).ForOperation("updatePayoutMethod");
        app.MapPost("/api/v1/withdrawals", async (HttpContext c, JsonElement body, CaptainPayoutService s, CancellationToken ct) => Versioned(c, await s.RequestAsync(Actor(c), RequestContracts.Decode<WithdrawalRequest>(body), Key(c), ct), p => p.Version)).ForOperation("requestWithdrawal");
        app.MapGet("/api/v1/withdrawals", async (HttpContext c, string? cursor, int? limit, CaptainPayoutService s, CancellationToken ct) => Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listWithdrawals");
        app.MapGet("/api/v1/withdrawals/{id:guid}", async (HttpContext c, Guid id, CaptainPayoutService s, CancellationToken ct) => Versioned(c, await s.GetAsync(Actor(c), id, ct), p => p.Version)).ForOperation("getWithdrawal");
        app.MapPost("/api/v1/withdrawals/{id:guid}/decision", async (HttpContext c, Guid id, JsonElement body, CaptainPayoutService s, CancellationToken ct) => Versioned(c, await s.DecideAsync(Actor(c), id, RequestContracts.Decode<Decision>(body), c.Version(), Key(c), ct), p => p.Version)).ForOperation("decideWithdrawal");

        app.MapPost("/api/v1/refunds", async (HttpContext c, JsonElement body, PaymentOperationsService s, CancellationToken ct) => Versioned(c, await s.RequestRefundAsync(Actor(c), RequestContracts.Decode<RefundRequest>(body), Key(c), ct), p => p.Version)).ForOperation("createRefund");
        app.MapGet("/api/v1/refunds", async (HttpContext c, string? cursor, int? limit, PaymentOperationsService s, CancellationToken ct) => Results.Ok(await s.RefundsAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listRefunds");
        app.MapPost("/api/v1/refunds/{id:guid}/decision", async (HttpContext c, Guid id, JsonElement body, PaymentOperationsService s, CancellationToken ct) => Versioned(c, await s.DecideRefundAsync(Actor(c), id, RequestContracts.Decode<Decision>(body), c.Version(), Key(c), ct), p => p.Version)).ForOperation("decideRefund");
        app.MapGet("/api/v1/payments/summary", async (HttpContext c, PaymentOperationsService s, CancellationToken ct) => Results.Ok(await s.SummaryAsync(Actor(c), ct))).ForOperation("getPaymentOperationsSummary");
        app.MapGet("/api/v1/payment-providers", async (HttpContext c, string? cursor, int? limit, PaymentOperationsService s, CancellationToken ct) => Results.Ok(await s.ProvidersAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listPaymentProviders");
        app.MapGet("/api/v1/payment-providers/{id:guid}", async (HttpContext c, Guid id, PaymentOperationsService s, CancellationToken ct) => Versioned(c, await s.ProviderAsync(Actor(c), id, ct), p => p.Version)).ForOperation("getPaymentProvider");
        app.MapPut("/api/v1/payment-providers/{id:guid}", async (HttpContext c, Guid id, JsonElement body, PaymentOperationsService s, CancellationToken ct) => Versioned(c, await s.SwitchAsync(Actor(c), id, RequestContracts.Decode<PaymentProviderUpdate>(body), c.Version(), Key(c), ct), p => p.Version)).ForOperation("updatePaymentProvider");
        app.MapGet("/api/v1/reconciliations", async (HttpContext c, string? cursor, int? limit, PaymentOperationsService s, CancellationToken ct) => Results.Ok(await s.RecordsAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listReconciliations");
        app.MapGet("/api/v1/reconciliations/{id:guid}", async (HttpContext c, Guid id, PaymentOperationsService s, CancellationToken ct) => Versioned(c, await s.RecordAsync(Actor(c), id, ct), p => p.Version)).ForOperation("getReconciliation");
        app.MapPost("/api/v1/reconciliations/{id:guid}/decision", async (HttpContext c, Guid id, JsonElement body, PaymentOperationsService s, CancellationToken ct) => Versioned(c, await s.ApproveRecordAsync(Actor(c), id, RequestContracts.Decode<Decision>(body), c.Version(), Key(c), ct), p => p.Version)).ForOperation("decideReconciliation");
    }

    private static T Required<T>(IConfiguration c, string key) where T : struct => c.GetValue<T?>(key) ?? throw new InvalidOperationException("Missing required configuration: Payments:" + key);
    private static string Key(HttpContext c) => c.Request.Headers["Idempotency-Key"].ToString();
    private static IResult Versioned<T>(HttpContext c, T value, Func<T, long> version) { c.Response.Headers.ETag = $"\"{version(value)}\""; return Results.Ok(value); }
    private static AuthenticatedActor Actor(HttpContext c) => new(c.ActorId(), Guid.Parse(c.User.FindFirstValue("sid")!), c.User.FindFirstValue(ClaimTypes.Role)!, c.User.FindAll("permission").Select(p => p.Value).ToArray());
}

/// <summary>Finishes payments whose rider or captain closed the app before the provider answered.</summary>
internal sealed class PaymentSettlementWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<PaymentSettlementWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PaymentSettlement>().AdvanceAllAsync(stoppingToken);
            }
            catch (Exception e) when (e is NpgsqlException or TimeoutException or InvalidOperationException { InnerException: NpgsqlException } or DbUpdateException)
            {
                logger.LogWarning("Payment settlement deferred by a database failure");
            }
            // Anything else is logged and tried again on the next tick: one bad record must not stop the server.
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Payment settlement failed with {Error}; it runs again on the next tick", e.GetType().Name);
            }
        }
    }
}
