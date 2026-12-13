// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Address(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("formattedAddress"), JsonRequired] string FormattedAddress,
    [property: JsonPropertyName("point"), JsonRequired] GeoPoint Point);
