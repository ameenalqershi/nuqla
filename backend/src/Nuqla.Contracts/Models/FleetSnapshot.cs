// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record FleetSnapshot(
    [property: JsonPropertyName("available"), JsonRequired] int Available,
    [property: JsonPropertyName("busy"), JsonRequired] int Busy,
    [property: JsonPropertyName("offline"), JsonRequired] int Offline,
    [property: JsonPropertyName("zones"), JsonRequired] IReadOnlyList<ZoneDemand> Zones,
    [property: JsonPropertyName("observedAt"), JsonRequired] DateTimeOffset ObservedAt);
