// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Zone(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("polygon"), JsonRequired] IReadOnlyList<GeoPoint> Polygon,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId,
    [property: JsonPropertyName("priceMultiplierBasisPoints"), JsonRequired] int PriceMultiplierBasisPoints,
    [property: JsonPropertyName("demand"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Demand = null);
