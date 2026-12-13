// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TripVehicle(
    [property: JsonPropertyName("make"), JsonRequired] string Make,
    [property: JsonPropertyName("model"), JsonRequired] string Model,
    [property: JsonPropertyName("color"), JsonRequired] string Color,
    [property: JsonPropertyName("plate"), JsonRequired] string Plate,
    [property: JsonPropertyName("categoryName"), JsonRequired] string CategoryName,
    [property: JsonPropertyName("seats"), JsonRequired] int Seats);
