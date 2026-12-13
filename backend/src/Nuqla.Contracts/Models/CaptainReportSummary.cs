// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CaptainReportSummary(
    [property: JsonPropertyName("activeCaptains"), JsonRequired] int ActiveCaptains,
    [property: JsonPropertyName("averageAcceptanceBasisPoints"), JsonRequired] int AverageAcceptanceBasisPoints,
    [property: JsonPropertyName("averageCancellationBasisPoints"), JsonRequired] int AverageCancellationBasisPoints,
    [property: JsonPropertyName("averageRating"), JsonRequired] double AverageRating,
    [property: JsonPropertyName("averageOnlineMinutes"), JsonRequired] double AverageOnlineMinutes);
