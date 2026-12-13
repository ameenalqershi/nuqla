// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record MapContext(
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId,
    [property: JsonPropertyName("cityName"), JsonRequired] string CityName,
    [property: JsonPropertyName("point"), JsonRequired] GeoPoint Point,
    [property: JsonPropertyName("streetName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StreetName = null,
    [property: JsonPropertyName("districtName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DistrictName = null);
