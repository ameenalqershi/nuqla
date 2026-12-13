// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record DemandForecast(
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId,
    [property: JsonPropertyName("zones"), JsonRequired] IReadOnlyList<ZoneDemand> Zones,
    [property: JsonPropertyName("recommendedCaptainCount"), JsonRequired] int RecommendedCaptainCount,
    [property: JsonPropertyName("generatedAt"), JsonRequired] DateTimeOffset GeneratedAt,
    [property: JsonPropertyName("forecastZones"), JsonRequired] IReadOnlyList<ForecastZone> ForecastZones,
    [property: JsonPropertyName("historicalDaily"), JsonRequired] IReadOnlyList<DailyEarnings> HistoricalDaily,
    [property: JsonPropertyName("peakFrom"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PeakFrom = null,
    [property: JsonPropertyName("peakTo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PeakTo = null);
