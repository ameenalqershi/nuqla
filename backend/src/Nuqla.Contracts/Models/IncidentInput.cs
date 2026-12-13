// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record IncidentInput(
    [property: JsonPropertyName("category"), JsonRequired] string Category,
    [property: JsonPropertyName("description"), JsonRequired] string Description,
    [property: JsonPropertyName("tripId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TripId = null,
    [property: JsonPropertyName("location"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? Location = null,
    [property: JsonPropertyName("attachmentIds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? AttachmentIds = null);
