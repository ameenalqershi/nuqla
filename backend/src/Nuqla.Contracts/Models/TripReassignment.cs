// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TripReassignment(
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);
