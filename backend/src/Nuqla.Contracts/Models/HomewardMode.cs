// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record HomewardMode(
    [property: JsonPropertyName("destination"), JsonRequired] GeoPoint Destination,
    [property: JsonPropertyName("until"), JsonRequired] DateTimeOffset Until,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled);
