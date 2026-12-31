using Nuqla.Domain.Common;

namespace Nuqla.Domain.Support;

public enum NoticeDeliveryStatus { Pending, Delivered, Failed }

/// <summary>A recipient-specific inbox record. Delivery status refers to external
/// delivery, not merely creation of an inbox record.</summary>
public sealed class RecipientNotice
{
    /// <summary>A trip event. Its fixed text holds nothing private, so push may show it.</summary>
    public const string TripKind = "trip";
    /// <summary>A trip request to a captain: useful for seconds, never listed in the inbox.</summary>
    public const string OfferKind = "trip.offer";
    private RecipientNotice() { }
    public TimeSpan PushLifetime => Kind == OfferKind ? TimeSpan.FromSeconds(30) : TimeSpan.FromDays(1);
    public RecipientNotice(Guid recipientId, string title, string body, string kind,
        DateTimeOffset createdAt, Guid? resourceId = null, string? resourceKind = null)
    {
        if (recipientId == Guid.Empty || resourceId == Guid.Empty)
            throw new ArgumentException("Invalid identifier.");
        if ((resourceId is null) != (resourceKind is null))
            throw new ArgumentException("Resource identifier and kind must be paired.");
        Id = Guid.NewGuid();
        RecipientId = recipientId;
        Title = Text(title, 200);
        Body = Text(body, 5000);
        Kind = Text(kind, 100);
        ResourceId = resourceId;
        ResourceKind = resourceKind is null ? null : Text(resourceKind, 100);
        CreatedAt = createdAt.ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public Guid RecipientId { get; private set; }
    public string Title { get; private set; } = null!;
    public string Body { get; private set; } = null!;
    public string Kind { get; private set; } = null!;
    public Guid? ResourceId { get; private set; }
    public string? ResourceKind { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    public NoticeDeliveryStatus DeliveryStatus { get; private set; }
    public DateTimeOffset? DeliveryUpdatedAt { get; private set; }

    public void MarkRead(Guid actorId, DateTimeOffset now)
    {
        if (actorId != RecipientId) throw new UnauthorizedAccessException("Notice ownership required.");
        if (now < CreatedAt) throw new ArgumentException("Invalid read time.");
        ReadAt ??= now.ToUniversalTime();
    }

    // Called only by a trusted delivery worker on authenticated provider evidence.
    public void RecordDeliveryResult(NoticeDeliveryStatus result, DateTimeOffset now)
    {
        if (result is not (NoticeDeliveryStatus.Delivered or NoticeDeliveryStatus.Failed))
            throw new ArgumentOutOfRangeException(nameof(result));
        if (now < CreatedAt || now < DeliveryUpdatedAt)
            throw new ArgumentException("Stale delivery result.");
        if (DeliveryStatus == NoticeDeliveryStatus.Delivered) return;
        DeliveryStatus = result;
        DeliveryUpdatedAt = now.ToUniversalTime();
    }

    private static string Text(string value, int max)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max || !StoredText.Fits(value))
            throw new ArgumentException("Invalid notice text.");
        return value.Trim();
    }
}
