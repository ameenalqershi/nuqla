// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record RouteGeometry(
    [property: JsonPropertyName("points"), JsonRequired] IReadOnlyList<GeoPoint> Points,
    [property: JsonPropertyName("distanceMeters"), JsonRequired] long DistanceMeters,
    [property: JsonPropertyName("durationSeconds"), JsonRequired] int DurationSeconds,
    [property: JsonPropertyName("calculatedAt"), JsonRequired] DateTimeOffset CalculatedAt);
