// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CaptainLocation(
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("location"), JsonRequired] LocationUpdate Location,
    [property: JsonPropertyName("availability"), JsonRequired] string Availability);
