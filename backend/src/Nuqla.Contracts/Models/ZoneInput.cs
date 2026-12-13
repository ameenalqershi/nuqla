// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ZoneInput(
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("polygon"), JsonRequired] IReadOnlyList<GeoPoint> Polygon,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId,
    [property: JsonPropertyName("priceMultiplierBasisPoints"), JsonRequired] int PriceMultiplierBasisPoints);
