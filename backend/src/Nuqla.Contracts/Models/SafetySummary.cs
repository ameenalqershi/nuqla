// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record SafetySummary(
    [property: JsonPropertyName("activeSos"), JsonRequired] int ActiveSos,
    [property: JsonPropertyName("routeDeviationAlerts"), JsonRequired] int RouteDeviationAlerts,
    [property: JsonPropertyName("suspectedFraud"), JsonRequired] int SuspectedFraud);
