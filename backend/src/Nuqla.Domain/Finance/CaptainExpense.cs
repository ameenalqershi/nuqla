using Nuqla.Domain.Common;

namespace Nuqla.Domain.Finance;

/// <summary>A cost the captain wrote down for themselves. It never changes what the captain
/// or the company owes; only the captain reads it.</summary>
public sealed class CaptainExpense
{
    public static readonly string[] Categories = ["fuel", "maintenance", "cleaning", "fine", "other"];
    public const long MaximumMinor = 1_000_000_000;
    private CaptainExpense() { }
    public CaptainExpense(Guid captainId, long amountMinor, string category, DateTimeOffset incurredAt, string? notes, DateTimeOffset now)
    {
        if (captainId == Guid.Empty || amountMinor is < 1 or > MaximumMinor || !Categories.Contains(category, StringComparer.Ordinal) ||
            incurredAt > now || incurredAt < now.AddYears(-1) || notes is { Length: 0 or > 500 } || !StoredText.Fits(notes))
            throw new ArgumentException("Invalid expense.");
        Id = Guid.NewGuid(); CaptainId = captainId; AmountMinor = amountMinor; Category = category;
        IncurredAt = incurredAt.ToUniversalTime(); Notes = notes; CreatedAt = now.ToUniversalTime();
    }
    public Guid Id { get; private set; }
    public Guid CaptainId { get; private set; }
    public long AmountMinor { get; private set; }
    public string Category { get; private set; } = "";
    public DateTimeOffset IncurredAt { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
