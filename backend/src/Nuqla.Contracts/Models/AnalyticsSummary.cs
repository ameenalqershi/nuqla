// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record AnalyticsSummary(
    [property: JsonPropertyName("completionBasisPoints"), JsonRequired] int CompletionBasisPoints,
    [property: JsonPropertyName("completionChangeBasisPoints"), JsonRequired] int CompletionChangeBasisPoints,
    [property: JsonPropertyName("averageWaitSeconds"), JsonRequired] int AverageWaitSeconds,
    [property: JsonPropertyName("waitChangeSeconds"), JsonRequired] int WaitChangeSeconds,
    [property: JsonPropertyName("cancellationBasisPoints"), JsonRequired] int CancellationBasisPoints,
    [property: JsonPropertyName("cancellationChangeBasisPoints"), JsonRequired] int CancellationChangeBasisPoints,
    [property: JsonPropertyName("satisfactionRating"), JsonRequired] double SatisfactionRating,
    [property: JsonPropertyName("daily"), JsonRequired] IReadOnlyList<Metric> Daily,
    [property: JsonPropertyName("peakFrom"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PeakFrom = null,
    [property: JsonPropertyName("peakTo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PeakTo = null);
