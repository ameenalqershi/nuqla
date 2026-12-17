// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ZoneDemand(
    [property: JsonPropertyName("zoneId"), JsonRequired] Guid ZoneId,
    [property: JsonPropertyName("zoneName"), JsonRequired] string ZoneName,
    [property: JsonPropertyName("demand"), JsonRequired] string Demand,
    [property: JsonPropertyName("availableCaptains"), JsonRequired] int AvailableCaptains,
    [property: JsonPropertyName("pendingTrips"), JsonRequired] int PendingTrips,
    [property: JsonPropertyName("center"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? Center = null);
