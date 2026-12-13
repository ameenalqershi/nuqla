// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TripChangedEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("status"), JsonRequired] string Status);
