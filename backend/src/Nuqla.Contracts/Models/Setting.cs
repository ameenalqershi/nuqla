// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Setting(
    [property: JsonPropertyName("key"), JsonRequired] string Key,
    [property: JsonPropertyName("value"), JsonRequired] string Value,
    [property: JsonPropertyName("version"), JsonRequired] long Version);
