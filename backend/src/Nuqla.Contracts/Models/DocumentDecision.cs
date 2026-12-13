// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record DocumentDecision(
    [property: JsonPropertyName("decision"), JsonRequired] string Decision,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null,
    [property: JsonPropertyName("reuploadInstructions"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReuploadInstructions = null);
