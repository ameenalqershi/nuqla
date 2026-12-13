// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record VehicleFleetSummary(
    [property: JsonPropertyName("categories"), JsonRequired] IReadOnlyList<VehicleCategoryCount> Categories,
    [property: JsonPropertyName("expiredDocumentVehicles"), JsonRequired] int ExpiredDocumentVehicles);
