// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record FleetManagementSummary(
    [property: JsonPropertyName("availableCaptains"), JsonRequired] int AvailableCaptains,
    [property: JsonPropertyName("pendingCaptains"), JsonRequired] int PendingCaptains,
    [property: JsonPropertyName("suspendedCaptains"), JsonRequired] int SuspendedCaptains,
    [property: JsonPropertyName("averageRating"), JsonRequired] double AverageRating,
    [property: JsonPropertyName("expiredDocumentVehicles"), JsonRequired] int ExpiredDocumentVehicles);
