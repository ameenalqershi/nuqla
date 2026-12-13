// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record AuditDetail(
    [property: JsonPropertyName("event"), JsonRequired] AuditEvent Event,
    [property: JsonPropertyName("actorDisplayName"), JsonRequired] string ActorDisplayName,
    [property: JsonPropertyName("previousValue"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PreviousValue = null,
    [property: JsonPropertyName("newValue"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NewValue = null);
