// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record StreamEventHeader(
    [property: JsonPropertyName("eventId"), JsonRequired] Guid EventId,
    [property: JsonPropertyName("streamId"), JsonRequired] string StreamId,
    [property: JsonPropertyName("sequence"), JsonRequired] long Sequence,
    [property: JsonPropertyName("occurredAt"), JsonRequired] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("resourceVersion"), JsonRequired] long ResourceVersion);
