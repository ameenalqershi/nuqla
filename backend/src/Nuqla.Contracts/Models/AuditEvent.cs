// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record AuditEvent(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("actorId"), JsonRequired] Guid ActorId,
    [property: JsonPropertyName("action"), JsonRequired] string Action,
    [property: JsonPropertyName("resourceType"), JsonRequired] string ResourceType,
    [property: JsonPropertyName("occurredAt"), JsonRequired] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("correlationId"), JsonRequired] string CorrelationId,
    [property: JsonPropertyName("actorDisplayName"), JsonRequired] string ActorDisplayName,
    [property: JsonPropertyName("resourceId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ResourceId = null);
