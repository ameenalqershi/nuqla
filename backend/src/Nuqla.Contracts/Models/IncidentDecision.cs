// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record IncidentDecision(
    [property: JsonPropertyName("decision"), JsonRequired] string Decision,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode,
    [property: JsonPropertyName("assignedStaffId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AssignedStaffId = null,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);
