using System.Text.Json;

namespace Nuqla.Infrastructure.Persistence;

/// <summary>Durable event awaiting publication; publishing and consumer deduplication are later features.</summary>
public sealed class OutboxMessage
{
    private OutboxMessage() { }
    public OutboxMessage(Guid id, string eventType, string payload, DateTimeOffset occurredAt)
    {
        if (id == Guid.Empty) throw new ArgumentException("Event ID required", nameof(id));
        if (string.IsNullOrWhiteSpace(eventType) || eventType.Length > 160) throw new ArgumentException("Invalid event type", nameof(eventType));
        using var document = JsonDocument.Parse(payload);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("Object payload required", nameof(payload));
        Id = id;
        EventType = eventType;
        Payload = payload;
        OccurredAt = occurredAt.ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public string EventType { get; private set; } = null!;
    public string Payload { get; private set; } = null!;
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
}
