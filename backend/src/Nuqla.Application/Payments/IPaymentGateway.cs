using Nuqla.Domain.Payments;

namespace Nuqla.Application.Payments;

public enum GatewayDirection { Collect, Refund, Payout }
/// <summary>One money movement outside NUQLA. The operation identity makes a repeated call the same movement.</summary>
public sealed record GatewayOrder(Guid OperationId, GatewayDirection Direction, Guid ProviderId, long AmountMinor,
    DateTimeOffset SubmittedAt, string? Account = null);
public sealed record GatewayResult(PaymentStatus Status, string Reference, long AmountMinor, string? FailureCode = null);
public sealed class PaymentGatewayUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
public sealed record GatewayProvider(Guid Id, string Name);

/// <summary>The only part to replace when a real payment provider is contracted. Wallet, trips, refunds and
/// withdrawals never know which implementation answers.</summary>
public interface IPaymentGateway
{
    /// <summary>"sandbox" or "production". The apps label every sandbox operation as a trial.</summary>
    string Mode { get; }
    IReadOnlyList<GatewayProvider> Providers { get; }
    /// <summary>Sends the order the first time and reads its state every later time. Must be idempotent by
    /// OperationId. Pending means ask again; only a final answer may be Succeeded or Failed.
    /// Throws <see cref="PaymentGatewayUnavailableException"/> when the provider cannot be reached.</summary>
    Task<GatewayResult> ProcessAsync(GatewayOrder order, CancellationToken ct);
}

public sealed record ElectronicPaymentPolicy(long MinimumMinor, long MaximumMinor, TimeSpan QuoteLifetime)
{
    public void Validate()
    {
        if (MinimumMinor < 1 || MaximumMinor < MinimumMinor || MaximumMinor > 100_000_000_000 || QuoteLifetime <= TimeSpan.Zero || QuoteLifetime > TimeSpan.FromHours(1))
            throw new InvalidOperationException("Bounded payment amounts and quote lifetime required.");
    }
}

/// <summary>The rider's automatic tip. Absent while electronic payment is off.</summary>
public interface IAutoTipStore
{
    Task<int> ReadAsync(Guid rider, CancellationToken ct);
    /// <summary>Saves inside the caller's transaction.</summary>
    Task StageAsync(Guid rider, int basisPoints, CancellationToken ct);
}
