// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TripRoute(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("route"), JsonRequired] RouteGeometry Route,
    [property: JsonPropertyName("remainingDistanceMeters"), JsonRequired] long RemainingDistanceMeters,
    [property: JsonPropertyName("remainingSeconds"), JsonRequired] int RemainingSeconds,
    [property: JsonPropertyName("version"), JsonRequired] long Version);
