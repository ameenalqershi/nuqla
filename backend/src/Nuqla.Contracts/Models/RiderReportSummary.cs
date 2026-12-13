// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record RiderReportSummary(
    [property: JsonPropertyName("activeRiders"), JsonRequired] int ActiveRiders,
    [property: JsonPropertyName("newRiders"), JsonRequired] int NewRiders,
    [property: JsonPropertyName("retentionBasisPoints"), JsonRequired] int RetentionBasisPoints,
    [property: JsonPropertyName("averageTrips"), JsonRequired] double AverageTrips,
    [property: JsonPropertyName("complaints"), JsonRequired] int Complaints);
