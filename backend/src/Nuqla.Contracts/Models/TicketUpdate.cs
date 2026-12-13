// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TicketUpdate(
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("assignedStaffId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AssignedStaffId = null,
    [property: JsonPropertyName("message"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Message = null,
    [property: JsonPropertyName("attachmentIds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? AttachmentIds = null);
