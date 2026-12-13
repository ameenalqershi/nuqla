// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Incident(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("category"), JsonRequired] string Category,
    [property: JsonPropertyName("createdAt"), JsonRequired] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("updatedAt"), JsonRequired] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("tripId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TripId = null,
    [property: JsonPropertyName("assignedStaffId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AssignedStaffId = null,
    [property: JsonPropertyName("tripReference"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TripReference = null,
    [property: JsonPropertyName("assignedStaffName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AssignedStaffName = null);
