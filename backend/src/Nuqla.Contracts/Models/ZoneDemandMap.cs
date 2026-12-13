// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ZoneDemandMap(
    [property: JsonPropertyName("zones"), JsonRequired] IReadOnlyList<ZoneDemand> Zones,
    [property: JsonPropertyName("generatedAt"), JsonRequired] DateTimeOffset GeneratedAt);
