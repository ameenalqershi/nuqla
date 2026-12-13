// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Vehicle(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("categoryId"), JsonRequired] Guid CategoryId,
    [property: JsonPropertyName("make"), JsonRequired] string Make,
    [property: JsonPropertyName("model"), JsonRequired] string Model,
    [property: JsonPropertyName("plate"), JsonRequired] string Plate,
    [property: JsonPropertyName("color"), JsonRequired] string Color,
    [property: JsonPropertyName("seats"), JsonRequired] int Seats,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("manufactureYear"), JsonRequired] int ManufactureYear);
