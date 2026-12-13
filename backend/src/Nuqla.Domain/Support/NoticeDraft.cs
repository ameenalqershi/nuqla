namespace Nuqla.Domain.Support;

/// <summary>Immutable preview content with creator-bound, expiring, one-time confirmation.
/// Persistence must serialize confirmation and outbox enqueue in one transaction.</summary>
public sealed class NoticeDraft
{
    private NoticeDraft() { }
    public NoticeDraft(Guid creatorId, string title, string body, string audience,
        int recipientCount, DateTimeOffset now, Guid? cityId = null,
        DateTimeOffset? scheduledAt = null)
    {
        if (creatorId == Guid.Empty || cityId == Guid.Empty || recipientCount < 0)
            throw new ArgumentException("Invalid preview data.");
        if (audience is not ("riders" or "captains" or "staff" or "all"))
            throw new ArgumentException("Invalid audience.");
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200 ||
            string.IsNullOrWhiteSpace(body) || body.Trim().Length > 5000)
            throw new ArgumentException("Invalid notice text.");
        if (scheduledAt < now) throw new ArgumentException("Schedule is in the past.");
        Id = Guid.NewGuid();
        CreatorId = creatorId;
        Title = title.Trim();
        Body = body.Trim();
        Audience = audience;
        RecipientCount = recipientCount;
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
    public Guid? CityId { get; private set; }
    public DateTimeOffset? ScheduledAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }

    public void Confirm(Guid actorId, int currentRecipientCount, DateTimeOffset now)
    {
        if (actorId != CreatorId) throw new UnauthorizedAccessException("Preview ownership required.");
        if (ConfirmedAt is not null || now >= ExpiresAt || now < CreatedAt ||
            (ScheduledAt is { } schedule && schedule < now) ||
            currentRecipientCount != RecipientCount || RecipientCount == 0)
            throw new InvalidOperationException("state_conflict");
        ConfirmedAt = now.ToUniversalTime();
    }
}
