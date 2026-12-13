// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CaptainAvailabilityEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("availability"), JsonRequired] string Availability);
