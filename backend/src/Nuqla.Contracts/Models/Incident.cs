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
    [property: JsonPropertyName("assignedStaffName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AssignedStaffName = null,
    [property: JsonPropertyName("description"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description = null,
    [property: JsonPropertyName("location"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? Location = null,
    [property: JsonPropertyName("contactRole"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ContactRole = null,
    [property: JsonPropertyName("contactName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ContactName = null,
    [property: JsonPropertyName("contactPhone"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ContactPhone = null,
    [property: JsonPropertyName("decisionReason"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DecisionReason = null,
    [property: JsonPropertyName("decisionNotes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DecisionNotes = null);
