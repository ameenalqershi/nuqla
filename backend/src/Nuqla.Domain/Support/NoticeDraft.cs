using System.Security.Cryptography;
using System.Text;

namespace Nuqla.Domain.Support;

/// <summary>Immutable preview content and exact recipient-set digest, creator-bound,
/// expiring one-time confirmation. No count-only confirmation is permitted.</summary>
public sealed class NoticeDraft
{
    private NoticeDraft() { }
    public const int MaxRecipients = 1000;
    public NoticeDraft(Guid creatorId, string title, string body, string audience,
        IReadOnlyCollection<Guid> recipients, DateTimeOffset now, Guid? cityId = null,
        DateTimeOffset? scheduledAt = null)
    {
        if (creatorId == Guid.Empty || cityId == Guid.Empty)
            throw new ArgumentException("Invalid preview data.");
        if (audience is not ("riders" or "captains" or "staff" or "all"))
            throw new ArgumentException("Invalid audience.");
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200 ||
            string.IsNullOrWhiteSpace(body) || body.Trim().Length > 5000)
            throw new ArgumentException("Invalid notice text.");
        if (scheduledAt < now) throw new ArgumentException("Schedule is in the past.");
        var canonical = CanonicalRecipients(recipients);
        Id = Guid.NewGuid();
        CreatorId = creatorId;
        Title = title.Trim();
        Body = body.Trim();
        Audience = audience;
        RecipientCount = canonical.Length;
        RecipientFingerprint = Fingerprint(canonical);
        CreatedAt = now.ToUniversalTime();
        ExpiresAt = CreatedAt.AddMinutes(10);
        CityId = cityId;
        ScheduledAt = scheduledAt?.ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public Guid CreatorId { get; private set; }
    public string Title { get; private set; } = null!;
    public string Body { get; private set; } = null!;
    public string Audience { get; private set; } = null!;
    public int RecipientCount { get; private set; }
    public string RecipientFingerprint { get; private set; } = null!;
    public Guid? CityId { get; private set; }
    public DateTimeOffset? ScheduledAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }

    public void Confirm(Guid actorId, IReadOnlyCollection<Guid> currentRecipients, DateTimeOffset now)
    {
        if (actorId != CreatorId) throw new UnauthorizedAccessException("Preview ownership required.");
        var canonical = CanonicalRecipients(currentRecipients);
        if (ConfirmedAt is not null || now >= ExpiresAt || now < CreatedAt ||
            (ScheduledAt is { } schedule && schedule < now) ||
            canonical.Length != RecipientCount || RecipientCount == 0 ||
            !string.Equals(Fingerprint(canonical), RecipientFingerprint, StringComparison.Ordinal))
            throw new InvalidOperationException("state_conflict");
        ConfirmedAt = now.ToUniversalTime();
    }

    public bool MatchesRecipients(IReadOnlyCollection<Guid> recipients) =>
        string.Equals(Fingerprint(CanonicalRecipients(recipients)), RecipientFingerprint, StringComparison.Ordinal);

    public static Guid[] CanonicalRecipients(IReadOnlyCollection<Guid> recipients)
    {
        if (recipients.Count > MaxRecipients || recipients.Any(id => id == Guid.Empty) ||
            recipients.Distinct().Count() != recipients.Count)
            throw new ArgumentException("Invalid or oversized audience.");
        return recipients.OrderBy(id => id).ToArray();
    }

    private static string Fingerprint(IEnumerable<Guid> canonical) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join(",", canonical.Select(id => id.ToString("N"))))));
}
