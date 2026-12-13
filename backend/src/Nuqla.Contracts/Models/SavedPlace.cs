// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record SavedPlace(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("address"), JsonRequired] Address Address,
    [property: JsonPropertyName("version"), JsonRequired] long Version);
