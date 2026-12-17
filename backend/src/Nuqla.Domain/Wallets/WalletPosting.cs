namespace Nuqla.Domain.Wallets;

public enum WalletBucket { Clearing, Available, Held }
/// <summary>Payment pays a trip or tip, Earning credits a captain, Payout sends held money out, Refund returns it to a rider.</summary>
public enum WalletPostingKind { Funding, Transfer, Hold, Release, Payment, Earning, Payout, Refund }

/// <summary>One immutable journal row contains exactly two equal and opposite
/// legs, in integer YER minor units. Null owner denotes external clearing,
/// never an end-user wallet. Positive wallet credits increase customer liability;
/// clearing debits represent externally verified funding, not platform revenue.</summary>
public sealed class WalletPosting
{
    private WalletPosting() { }
    public Guid Id { get; private set; }
    public WalletPostingKind Kind { get; private set; }
    public Guid ReferenceId { get; private set; }
    public Guid EvidenceId { get; private set; }
    public Guid? FromOwnerId { get; private set; }
    public WalletBucket FromBucket { get; private set; }
    public Guid? ToOwnerId { get; private set; }
    public WalletBucket ToBucket { get; private set; }
    public long AmountMinor { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    public static WalletPosting Create(WalletPostingKind kind, Guid referenceId,
        Guid evidenceId, Guid owner, Guid? recipient, long amount, DateTimeOffset at)
    {
        if (referenceId == Guid.Empty || evidenceId == Guid.Empty ||
            owner == Guid.Empty || amount <= 0)
            throw new ArgumentException("Valid posting evidence, owner and positive minor units required.");
        var p = new WalletPosting
        {
            Id = Guid.NewGuid(), Kind = kind, ReferenceId = referenceId,
            EvidenceId = evidenceId, AmountMinor = amount,
            OccurredAt = new DateTimeOffset(at.UtcTicks - at.UtcTicks % 10, TimeSpan.Zero)
        };
        switch (kind)
        {
            case WalletPostingKind.Funding or WalletPostingKind.Earning or WalletPostingKind.Refund when recipient is null:
                p.FromBucket = WalletBucket.Clearing;
                p.ToOwnerId = owner; p.ToBucket = WalletBucket.Available;
                break;
            case WalletPostingKind.Transfer when recipient is { } other && other != Guid.Empty && other != owner:
                p.FromOwnerId = owner; p.FromBucket = WalletBucket.Available;
                p.ToOwnerId = other; p.ToBucket = WalletBucket.Available;
                break;
            case WalletPostingKind.Hold when recipient is null:
                p.FromOwnerId = owner; p.FromBucket = WalletBucket.Available;
                p.ToOwnerId = owner; p.ToBucket = WalletBucket.Held;
                break;
            case WalletPostingKind.Release when recipient is null:
                p.FromOwnerId = owner; p.FromBucket = WalletBucket.Held;
                p.ToOwnerId = owner; p.ToBucket = WalletBucket.Available;
                break;
            case WalletPostingKind.Payment or WalletPostingKind.Payout when recipient is null:
                p.FromOwnerId = owner; p.FromBucket = kind == WalletPostingKind.Payout ? WalletBucket.Held : WalletBucket.Available;
                p.ToBucket = WalletBucket.Clearing;
                break;
            default: throw new ArgumentException("Invalid posting legs.");
        }
        return p;
    }
}
