// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TripReportSummary(
    [property: JsonPropertyName("totalTrips"), JsonRequired] int TotalTrips,
    [property: JsonPropertyName("completedTrips"), JsonRequired] int CompletedTrips,
    [property: JsonPropertyName("completedBasisPoints"), JsonRequired] int CompletedBasisPoints,
    [property: JsonPropertyName("cancelledTrips"), JsonRequired] int CancelledTrips,
    [property: JsonPropertyName("cancelledBasisPoints"), JsonRequired] int CancelledBasisPoints,
    [property: JsonPropertyName("averagePickupSeconds"), JsonRequired] int AveragePickupSeconds,
    [property: JsonPropertyName("averageFare"), JsonRequired] Money AverageFare,
    [property: JsonPropertyName("topCityName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TopCityName = null);
