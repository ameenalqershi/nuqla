// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CaptainPerformance(
    [property: JsonPropertyName("rating"), JsonRequired] double Rating,
    [property: JsonPropertyName("acceptanceBasisPoints"), JsonRequired] int AcceptanceBasisPoints,
    [property: JsonPropertyName("cancellationBasisPoints"), JsonRequired] int CancellationBasisPoints,
    [property: JsonPropertyName("completionBasisPoints"), JsonRequired] int CompletionBasisPoints,
    [property: JsonPropertyName("daily"), JsonRequired] IReadOnlyList<Metric> Daily,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To,
    [property: JsonPropertyName("acceptanceChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AcceptanceChangeBasisPoints = null,
    [property: JsonPropertyName("cancellationChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CancellationChangeBasisPoints = null);
