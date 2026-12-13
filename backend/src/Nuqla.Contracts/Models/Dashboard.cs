// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Dashboard(
    [property: JsonPropertyName("metrics"), JsonRequired] IReadOnlyList<Metric> Metrics,
    [property: JsonPropertyName("generatedAt"), JsonRequired] DateTimeOffset GeneratedAt);
