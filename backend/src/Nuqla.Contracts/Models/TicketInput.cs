// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TicketInput(
    [property: JsonPropertyName("subject"), JsonRequired] string Subject,
    [property: JsonPropertyName("category"), JsonRequired] string Category,
    [property: JsonPropertyName("message"), JsonRequired] string Message,
    [property: JsonPropertyName("tripId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TripId = null,
    [property: JsonPropertyName("attachmentIds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? AttachmentIds = null);
