// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record VehicleCategoryCount(
    [property: JsonPropertyName("categoryId"), JsonRequired] Guid CategoryId,
    [property: JsonPropertyName("categoryName"), JsonRequired] string CategoryName,
    [property: JsonPropertyName("vehicleCount"), JsonRequired] int VehicleCount);
