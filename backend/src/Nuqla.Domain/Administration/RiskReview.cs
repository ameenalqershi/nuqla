namespace Nuqla.Domain.Administration;

public enum RiskReviewStatus { Pending, Cleared, Confirmed }

/// <summary>An unusual operation waiting for a person. Finding one never blocks anybody:
/// a member of staff looks at it and decides.</summary>
public sealed class RiskReview
{
    public static readonly string[] Rules = ["failed_top_ups", "duplicate_payment", "quick_transfer", "unusual_withdrawal", "shared_payout_account", "repeated_pair"];
    public static readonly string[] Reasons = ["confirmed_fraud", "account_misuse", "agreed_trips"];
    private RiskReview() { }
    public RiskReview(string rule, Guid operation, Guid account, string role, long amountMinor, string evidence, DateTimeOffset now)
    {
        if (!Rules.Contains(rule, StringComparer.Ordinal) || operation == Guid.Empty || account == Guid.Empty || role is not ("rider" or "captain") ||
            amountMinor < 0 || evidence.Length is 0 or > 300) throw new ArgumentException("Complete risk review required.");
        Id = Guid.NewGuid(); Rule = rule; OperationId = operation; AccountId = account; AccountRole = role;
        AmountMinor = amountMinor; Evidence = evidence; CreatedAt = now; Version = 1;
    }
    public Guid Id { get; private set; }
    public string Rule { get; private set; } = "";
    public Guid OperationId { get; private set; }
    public Guid AccountId { get; private set; }
    public string AccountRole { get; private set; } = "";
    public long AmountMinor { get; private set; }
    public string Evidence { get; private set; } = "";
    public RiskReviewStatus Status { get; private set; }
    public string? ReasonCode { get; private set; }
    public Guid? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public long Version { get; private set; }

    public void Decide(Guid staff, string? confirmedReason, DateTimeOffset now)
    {
        if (Status != RiskReviewStatus.Pending || staff == Guid.Empty || confirmedReason is not null && !Reasons.Contains(confirmedReason, StringComparer.Ordinal))
            throw new InvalidOperationException("Invalid review decision.");
        if (now < CreatedAt) throw new InvalidOperationException("A review cannot be decided before it was raised.");
        Status = confirmedReason is null ? RiskReviewStatus.Cleared : RiskReviewStatus.Confirmed;
        ReasonCode = confirmedReason; DecidedBy = staff; DecidedAt = now; Version++;
    }
}
