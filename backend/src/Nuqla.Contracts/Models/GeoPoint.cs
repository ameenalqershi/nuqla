// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record GeoPoint(
    [property: JsonPropertyName("latitude"), JsonRequired] double Latitude,
    [property: JsonPropertyName("longitude"), JsonRequired] double Longitude);
