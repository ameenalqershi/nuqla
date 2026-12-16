using Nuqla.Application.Identity;
using Nuqla.Domain.Payments;

namespace Nuqla.Application.Payments;

/// <summary>Verified durable approval, not a request DTO. Includes exact trip,
/// rider, provider, policy amount and unique approval evidence. Refunds require
/// independent scoped approval; tips require explicit limit/consent policy.
/// Fee-bearing, coupon-adjusted or other unsupported payment policies fail closed.</summary>
public sealed record ApprovedPayment(Guid ReferenceId, Guid EvidenceId, Guid ProviderId,
    Guid TripId, Guid RiderId, PaymentKind Kind, Guid? ParentId,
    long AmountMinor, long FeeMinor, string Currency);

public interface IPaymentAuthority
{
    // Resolve and fence approval in caller transaction, no external I/O or
    // independent commit. The caller already holds payment and session locks.
    Task<ApprovedPayment?> ReadApprovedAsync(AuthenticatedActor actor,
        PaymentKind kind, Guid referenceId, CancellationToken ct);
}

public sealed record VerifiedPaymentEvent(Guid ProviderId, Guid EventId, Guid OperationId,
    long AmountMinor, string Currency, PaymentStatus Result, string BodyHash);

/// <summary>Actual provider-specific adapters must authenticate raw signed
/// payloads before producing this event. No default adapter registration.</summary>
public interface IPaymentEventVerifier
{
    VerifiedPaymentEvent Verify(Guid providerId, ReadOnlyMemory<byte> body,
        ReadOnlyMemory<byte> signature, DateTimeOffset now);
}
