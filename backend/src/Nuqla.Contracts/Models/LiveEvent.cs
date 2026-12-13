// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record LiveEvent(
    [property: JsonPropertyName("eventId"), JsonRequired] Guid EventId,
    [property: JsonPropertyName("sequence"), JsonRequired] long Sequence,
    [property: JsonPropertyName("occurredAt"), JsonRequired] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("type"), JsonRequired] string Type,
    [property: JsonPropertyName("resourceId"), JsonRequired] Guid ResourceId,
    [property: JsonPropertyName("version"), JsonRequired] long Version);
