using Nuqla.Application.Payments;
using Nuqla.Domain.Payments;

namespace Nuqla.Infrastructure.Payments;

/// <summary>A trial provider that moves no real money. The host refuses to start with it outside Development and Testing.
/// The last two whole rials of an amount choose the outcome: 13 is refused, 14 stays pending and expires, everything else succeeds.</summary>
public sealed class SandboxPaymentGateway(TimeProvider clock, TimeSpan delay) : IPaymentGateway
{
    public static readonly TimeSpan PendingLifetime = TimeSpan.FromMinutes(10);
    private const string Trial = " (تجريبي)";
    public string Mode => "sandbox";
    // Stable identities: a real adapter keeps them for the same providers.
    public IReadOnlyList<GatewayProvider> Providers { get; } =
    [
        new(Guid.Parse("5b1f3c52-0d6e-4c1b-9a53-1d8f5a0c0001"), "جوالي" + Trial),
        new(Guid.Parse("5b1f3c52-0d6e-4c1b-9a53-1d8f5a0c0002"), "جيب" + Trial),
        new(Guid.Parse("5b1f3c52-0d6e-4c1b-9a53-1d8f5a0c0003"), "كاش" + Trial),
        new(Guid.Parse("5b1f3c52-0d6e-4c1b-9a53-1d8f5a0c0004"), "بيس" + Trial),
        new(Guid.Parse("5b1f3c52-0d6e-4c1b-9a53-1d8f5a0c0005"), "ون كاش" + Trial),
        new(Guid.Parse("5b1f3c52-0d6e-4c1b-9a53-1d8f5a0c0006"), "سبأكاش" + Trial),
        new(Guid.Parse("5b1f3c52-0d6e-4c1b-9a53-1d8f5a0c0007"), "فلوسك" + Trial),
    ];

    public Task<GatewayResult> ProcessAsync(GatewayOrder order, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (order.AmountMinor <= 0 || Providers.All(p => p.Id != order.ProviderId)) throw new ArgumentException("Unknown sandbox order.");
        var age = clock.GetUtcNow() - order.SubmittedAt;
        GatewayResult Answer(PaymentStatus status, string? failure = null) =>
            new(status, "SBX-" + order.OperationId.ToString("N")[..10].ToUpperInvariant(), order.AmountMinor, failure);
        return Task.FromResult((order.AmountMinor / 100 % 100) switch
        {
            14 => age < PendingLifetime ? Answer(PaymentStatus.Pending) : Answer(PaymentStatus.Failed, "expired"),
            _ when age < delay => Answer(PaymentStatus.Pending),
            13 => Answer(PaymentStatus.Failed, order.Direction == GatewayDirection.Payout ? "account_rejected" : "insufficient_funds"),
            _ => Answer(PaymentStatus.Succeeded),
        });
    }
}
