// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ReportSummary(
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("metrics"), JsonRequired] IReadOnlyList<Metric> Metrics,
    [property: JsonPropertyName("series"), JsonRequired] IReadOnlyList<Metric> Series,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To);
