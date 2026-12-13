// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ForecastZone(
    [property: JsonPropertyName("zoneId"), JsonRequired] Guid ZoneId,
    [property: JsonPropertyName("zoneName"), JsonRequired] string ZoneName,
    [property: JsonPropertyName("demand"), JsonRequired] string Demand,
    [property: JsonPropertyName("peakAt"), JsonRequired] DateTimeOffset PeakAt);
