using Nuqla.Domain.Common;

namespace Nuqla.Domain.Payments;

/// <summary>Postgres keeps microseconds; a stored time must read back as the same time.</summary>
internal static class Instant
{
    public static DateTimeOffset Of(DateTimeOffset at) => new(at.UtcTicks - at.UtcTicks % 10, TimeSpan.Zero);
    /// <summary>A lifetime that would store an expiry equal to the creation time is no lifetime.</summary>
    public static bool Lasts(DateTimeOffset now, TimeSpan lifetime) => lifetime > TimeSpan.Zero && Of(now + lifetime) > Of(now);
    /// <summary>A step never happens before the step it follows.</summary>
    public static void After(DateTimeOffset previous, DateTimeOffset now)
    {
        if (Of(now) < previous) throw new InvalidOperationException("A later step cannot happen before the earlier one.");
    }
}

/// <summary>Why a payment failed or was refused: a short code that the database can hold.</summary>
public static class ProviderFailure
{
    public const string Declined = "declined";
    public static bool Valid(string? code) => !string.IsNullOrWhiteSpace(code) && code.Length <= 60 && StoredText.Fits(code);
    /// <summary>A provider's unusable code must not keep the payment, and the money it holds, waiting for ever.</summary>
    public static string Of(string? code) => Valid(code) ? code! : Declined;
    internal static void Require(string? code) { if (!Valid(code)) throw new ArgumentException("A short storable reason required."); }
}

public enum TopUpStatus { Quoted, Pending, Succeeded, Failed }

/// <summary>Adding money to a rider wallet through an external provider. The quote and the
/// payment are one row, so what is paid is exactly what the rider reviewed.</summary>
public sealed class TopUp
{
    private TopUp() { }
    public TopUp(Guid rider, Guid provider, long amount, DateTimeOffset now, TimeSpan lifetime)
    {
        if (rider == Guid.Empty || provider == Guid.Empty || amount <= 0 || !Instant.Lasts(now, lifetime)) throw new ArgumentException("Invalid top-up.");
        Id = Guid.NewGuid(); RiderId = rider; ProviderId = provider; AmountMinor = amount;
        CreatedAt = UpdatedAt = Instant.Of(now); ExpiresAt = Instant.Of(now + lifetime); Version = 1;
    }
    public Guid Id { get; private set; }
    public Guid RiderId { get; private set; }
    public Guid ProviderId { get; private set; }
    public long AmountMinor { get; private set; }
    public TopUpStatus Status { get; private set; }
    public string? FailureCode { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>While pending: when the payment was sent to the provider.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }
    public long Version { get; private set; }

    public void Submit(DateTimeOffset now)
    {
        if (Status != TopUpStatus.Quoted || now >= ExpiresAt) throw new InvalidOperationException("The quote cannot be paid.");
        Instant.After(CreatedAt, now);
        Move(TopUpStatus.Pending, now);
    }
    public void Finish(string? failure, DateTimeOffset now)
    {
        if (Status != TopUpStatus.Pending) throw new InvalidOperationException("The top-up is not pending.");
        if (failure is not null) ProviderFailure.Require(failure);
        Instant.After(UpdatedAt, now);
        FailureCode = failure; Move(failure is null ? TopUpStatus.Succeeded : TopUpStatus.Failed, now);
    }
    private void Move(TopUpStatus next, DateTimeOffset now) { Status = next; UpdatedAt = Instant.Of(now); Version++; }
}

/// <summary>Money moving between two NUQLA wallets. It needs no provider.</summary>
public sealed class WalletTransfer
{
    private WalletTransfer() { }
    public WalletTransfer(Guid sender, Guid recipient, long amount, string? notes, DateTimeOffset now, TimeSpan lifetime)
    {
        if (sender == Guid.Empty || recipient == Guid.Empty || sender == recipient || amount <= 0 || notes is { Length: 0 or > 200 } || !StoredText.Fits(notes) || !Instant.Lasts(now, lifetime))
            throw new ArgumentException("Invalid transfer.");
        Id = Guid.NewGuid(); SenderId = sender; RecipientId = recipient; AmountMinor = amount; Notes = notes;
        CreatedAt = Instant.Of(now); ExpiresAt = Instant.Of(now + lifetime);
    }
    public Guid Id { get; private set; }
    public Guid SenderId { get; private set; }
    public Guid RecipientId { get; private set; }
    public long AmountMinor { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public void Complete(DateTimeOffset now)
    {
        if (CompletedAt is not null || now >= ExpiresAt) throw new InvalidOperationException("The transfer quote cannot be used.");
        Instant.After(CreatedAt, now);
        CompletedAt = Instant.Of(now);
    }
}

/// <summary>A transfer that was refused after its recipient was looked up. It counts against the lookups of an hour.</summary>
public sealed class MissedRecipient
{
    private MissedRecipient() { }
    public MissedRecipient(Guid sender, DateTimeOffset now)
    {
        if (sender == Guid.Empty) throw new ArgumentException("Sender required.");
        Id = Guid.NewGuid(); SenderId = sender; At = Instant.Of(now);
    }
    public Guid Id { get; private set; }
    public Guid SenderId { get; private set; }
    public DateTimeOffset At { get; private set; }
}

public enum RefundStatus { Pending, Approved, Succeeded, Failed, Rejected }

/// <summary>One staff member asks, a different one decides.</summary>
public sealed class RefundRequest
{
    public static readonly string[] Reasons = ["duplicate", "trip_cancelled", "wrong_amount", "service"];
    private RefundRequest() { }
    public RefundRequest(PaymentOperation payment, long amount, string reason, bool toWallet, Guid requestedBy, DateTimeOffset now)
    {
        if (payment.Kind == PaymentKind.Refund || payment.Status != PaymentStatus.Succeeded || amount <= 0 || amount > payment.AmountMinor ||
            !Reasons.Contains(reason, StringComparer.Ordinal) || requestedBy == Guid.Empty || Instant.Of(now) < payment.UpdatedAt)
            throw new ArgumentException("Invalid refund.");
        Id = Guid.NewGuid(); PaymentId = payment.Id; TripId = payment.TripId; RiderId = payment.RiderId; AmountMinor = amount;
        ReasonCode = reason; ToWallet = toWallet; RequestedBy = requestedBy; CreatedAt = UpdatedAt = Instant.Of(now); Version = 1;
    }
    public Guid Id { get; private set; }
    public Guid PaymentId { get; private set; }
    public Guid TripId { get; private set; }
    public Guid RiderId { get; private set; }
    public long AmountMinor { get; private set; }
    public string ReasonCode { get; private set; } = "";
    public bool ToWallet { get; private set; }
    public Guid RequestedBy { get; private set; }
    public Guid? DecidedBy { get; private set; }
    public RefundStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public long Version { get; private set; }

    public void Decide(Guid staff, bool approve, DateTimeOffset now)
    {
        if (Status != RefundStatus.Pending || staff == Guid.Empty || staff == RequestedBy) throw new InvalidOperationException("Another staff member must decide.");
        Instant.After(UpdatedAt, now);
        DecidedBy = staff; Move(approve ? RefundStatus.Approved : RefundStatus.Rejected, now);
    }
    public void Finish(bool succeeded, DateTimeOffset now)
    {
        if (Status != RefundStatus.Approved) throw new InvalidOperationException("The refund is not approved.");
        Move(succeeded ? RefundStatus.Succeeded : RefundStatus.Failed, now);
    }
    private void Move(RefundStatus next, DateTimeOffset now) { Instant.After(UpdatedAt, now); Status = next; UpdatedAt = Instant.Of(now); Version++; }
}

/// <summary>Where a captain receives withdrawn money.</summary>
public sealed class PayoutAccount
{
    private PayoutAccount() { }
    public PayoutAccount(Guid captain, Guid provider, string phone, DateTimeOffset now)
    {
        if (captain == Guid.Empty) throw new ArgumentException("Captain required.");
        Id = Guid.NewGuid(); CaptainId = captain; CreatedAt = Instant.Of(now); Change(provider, phone);
    }
    public Guid Id { get; private set; }
    public Guid CaptainId { get; private set; }
    public Guid ProviderId { get; private set; }
    public string Phone { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public long Version { get; private set; }
    public string Masked => Phone.Length < 4 ? "" : "•••• " + Phone[^3..];
    public void Change(Guid provider, string phone)
    {
        // A Yemeni mobile number, as the service accepts it: checked here too, so no caller can store anything else.
        if (provider == Guid.Empty || phone is null || !System.Text.RegularExpressions.Regex.IsMatch(phone, @"\A\+9677[0-9]{8}\z"))
            throw new ArgumentException("Invalid payout account.");
        ProviderId = provider; Phone = phone; Version++;
    }
    public void Erase() { Phone = ""; Version++; }
}

public enum PayoutStatus { Pending, Processing, Succeeded, Rejected, Failed }

/// <summary>A captain's withdrawal. The amount is held in the wallet from the request until the outcome is final.
/// The provider and the masked account are copied, so a later change never rewrites history.</summary>
public sealed class PayoutRequest
{
    private PayoutRequest() { }
    public PayoutRequest(PayoutAccount account, long amount, DateTimeOffset now)
    {
        // An account erased for privacy has no destination left to pay.
        if (amount <= 0 || account.Phone.Length == 0) throw new ArgumentException("Positive amount and a payout destination required.");
        if (Instant.Of(now) < account.CreatedAt) throw new ArgumentException("A withdrawal cannot precede its account.");
        Id = Guid.NewGuid(); CaptainId = account.CaptainId; AccountId = account.Id; ProviderId = account.ProviderId; MaskedAccount = account.Masked;
        AmountMinor = amount; CreatedAt = UpdatedAt = Instant.Of(now); Version = 1;
    }
    public Guid Id { get; private set; }
    public Guid CaptainId { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid ProviderId { get; private set; }
    public string MaskedAccount { get; private set; } = "";
    public long AmountMinor { get; private set; }
    public PayoutStatus Status { get; private set; }
    public string? ReasonCode { get; private set; }
    public Guid? DecidedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public long Version { get; private set; }

    public void Decide(Guid staff, bool approve, string? reason, DateTimeOffset now)
    {
        if (Status != PayoutStatus.Pending || staff == Guid.Empty || staff == CaptainId || !approve && string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("Invalid withdrawal decision.");
        if (!approve) ProviderFailure.Require(reason);
        Instant.After(UpdatedAt, now);
        DecidedBy = staff; ReasonCode = approve ? null : reason; Move(approve ? PayoutStatus.Processing : PayoutStatus.Rejected, now);
    }
    public void Finish(string? failure, DateTimeOffset now)
    {
        if (Status != PayoutStatus.Processing) throw new InvalidOperationException("The withdrawal is not being paid.");
        if (failure is not null) ProviderFailure.Require(failure);
        Instant.After(UpdatedAt, now);
        ReasonCode = failure; Move(failure is null ? PayoutStatus.Succeeded : PayoutStatus.Failed, now);
    }
    private void Move(PayoutStatus next, DateTimeOffset now) { Instant.After(UpdatedAt, now); Status = next; UpdatedAt = Instant.Of(now); Version++; }
}

/// <summary>What the provider reports about one finished operation, next to our own amount.</summary>
public sealed class ProviderRecord
{
    private ProviderRecord() { }
    public ProviderRecord(Guid operation, Guid provider, string reference, long ours, long theirs, DateTimeOffset now)
    {
        if (operation == Guid.Empty || provider == Guid.Empty || string.IsNullOrWhiteSpace(reference) || reference.Length > 100 || !StoredText.Fits(reference) || ours <= 0 || theirs < 0)
            throw new ArgumentException("Invalid provider record.");
        OperationId = operation; ProviderId = provider; Reference = reference; InternalMinor = ours; ProviderMinor = theirs; RecordedAt = Instant.Of(now); Version = 1;
    }
    public Guid OperationId { get; private set; }
    public Guid ProviderId { get; private set; }
    public string Reference { get; private set; } = "";
    public long InternalMinor { get; private set; }
    public long ProviderMinor { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public long Version { get; private set; }
    public bool Matched => InternalMinor == ProviderMinor;
    public void Approve(Guid staff, DateTimeOffset now)
    {
        if (staff == Guid.Empty || !Matched || ApprovedAt is not null) throw new InvalidOperationException("Only a matched record can be approved once.");
        Instant.After(RecordedAt, now);
        ApprovedBy = staff; ApprovedAt = Instant.Of(now); Version++;
    }
}

/// <summary>Whether staff switched a provider off. A provider without a row is on.</summary>
public sealed class ProviderSwitch
{
    private ProviderSwitch() { }
    public ProviderSwitch(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("Provider required.");
        ProviderId = id; Enabled = true; Version = 1;
    }
    public Guid ProviderId { get; private set; }
    public bool Enabled { get; private set; }
    public long Version { get; private set; }
    public void Set(bool enabled) { Enabled = enabled; Version++; }
}

/// <summary>The share of an electronically paid fare that a rider chose to add for the captain.</summary>
public sealed class AutoTip
{
    public static readonly int[] Choices = [0, 500, 1000, 2000, 3000];
    private AutoTip() { }
    public AutoTip(Guid rider)
    {
        if (rider == Guid.Empty) throw new ArgumentException("Rider required.");
        RiderId = rider;
    }
    public Guid RiderId { get; private set; }
    public int BasisPoints { get; private set; }
    public void Set(int basisPoints)
    {
        if (!Choices.Contains(basisPoints)) throw new ArgumentException("Unknown tip share.");
        BasisPoints = basisPoints;
    }
}
