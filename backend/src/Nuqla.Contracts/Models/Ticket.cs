// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Ticket(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("subject"), JsonRequired] string Subject,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("category"), JsonRequired] string Category,
    [property: JsonPropertyName("messages"), JsonRequired] IReadOnlyList<TicketMessage> Messages,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("createdAt"), JsonRequired] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("assignedStaffId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AssignedStaffId = null,
    [property: JsonPropertyName("tripId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TripId = null,
    [property: JsonPropertyName("priority"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Priority = null,
    [property: JsonPropertyName("requesterDisplayName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RequesterDisplayName = null,
    [property: JsonPropertyName("assignedStaffName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AssignedStaffName = null,
    [property: JsonPropertyName("tripReference"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TripReference = null);
