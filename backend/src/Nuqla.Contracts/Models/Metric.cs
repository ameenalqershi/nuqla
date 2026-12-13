// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Metric(
    [property: JsonPropertyName("key"), JsonRequired] string Key,
    [property: JsonPropertyName("value"), JsonRequired] double Value,
    [property: JsonPropertyName("unit"), JsonRequired] string Unit);
