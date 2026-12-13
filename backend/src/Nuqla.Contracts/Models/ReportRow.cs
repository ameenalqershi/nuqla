// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ReportRow(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("metrics"), JsonRequired] IReadOnlyList<Metric> Metrics);
