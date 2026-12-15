namespace Nuqla.Domain.Payments;

public enum PaymentKind { Fare, Tip, Refund }
public enum PaymentStatus { Pending, Succeeded, Failed }

/// <summary>External payment outcome, not a wallet posting or a settlement.
/// Amount, provider, trip and parent are immutable once reserved.</summary>
public sealed class PaymentOperation
{
    private PaymentOperation() { }
    public Guid Id { get; private set; }
    public Guid ReferenceId { get; private set; }
    public Guid EvidenceId { get; private set; }
    public Guid ProviderId { get; private set; }
    public Guid TripId { get; private set; }
    public Guid RiderId { get; private set; }
    public Guid? ParentId { get; private set; }
    public PaymentKind Kind { get; private set; }
    public PaymentStatus Status { get; private set; }
    public long AmountMinor { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public long Version { get; private set; }

    public static PaymentOperation Reserve(Guid reference, Guid evidence, Guid provider,
        Guid trip, Guid rider, PaymentKind kind, Guid? parent, long amount, DateTimeOffset now)
    {
        if (new[]{reference,evidence,provider,trip,rider}.Any(x=>x==Guid.Empty) ||
            amount<=0 || !Enum.IsDefined(kind) ||
            (kind==PaymentKind.Refund ? parent is null || parent==Guid.Empty : parent is not null))
            throw new ArgumentException("Invalid payment reservation.");
        return new()
        {
            Id=Guid.NewGuid(),ReferenceId=reference,EvidenceId=evidence,ProviderId=provider,
            TripId=trip,RiderId=rider,Kind=kind,ParentId=parent,AmountMinor=amount,
            Status=PaymentStatus.Pending,CreatedAt=now,UpdatedAt=now,Version=1
        };
    }
    public void Confirm(PaymentStatus result, DateTimeOffset at)
    {
        if (Status!=PaymentStatus.Pending || result is not (PaymentStatus.Succeeded or PaymentStatus.Failed) ||
            at<UpdatedAt) throw new InvalidOperationException("Invalid payment transition.");
        Status=result; UpdatedAt=at; Version=checked(Version+1);
    }
}

/// <summary>Immutable receipt of a verified provider event; no raw secret or
/// raw callback is retained. Event identity is scoped to its provider.</summary>
public sealed class PaymentEventReceipt
{
    private PaymentEventReceipt() { }
    public Guid ProviderId { get; private set; }
    public Guid EventId { get; private set; }
    public Guid OperationId { get; private set; }
    public string BodyHash { get; private set; } = "";
    public PaymentStatus Result { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }

    public PaymentEventReceipt(Guid provider, Guid eventId, Guid operation, string hash,
        PaymentStatus result, DateTimeOffset received)
    {
        if (provider==Guid.Empty || eventId==Guid.Empty || operation==Guid.Empty ||
            hash.Length!=64 || hash.Any(c=>c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')) ||
            result is not (PaymentStatus.Succeeded or PaymentStatus.Failed))
            throw new ArgumentException("Invalid payment event receipt.");
        ProviderId=provider; EventId=eventId; OperationId=operation; BodyHash=hash;
        Result=result; ReceivedAt=received;
    }
}
