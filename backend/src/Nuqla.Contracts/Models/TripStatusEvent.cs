// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TripStatusEvent(
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("occurredAt"), JsonRequired] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("eventKind"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EventKind = null);
