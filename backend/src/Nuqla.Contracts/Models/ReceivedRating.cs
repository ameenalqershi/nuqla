// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ReceivedRating(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("score"), JsonRequired] int Score,
    [property: JsonPropertyName("createdAt"), JsonRequired] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("comment"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Comment = null);
