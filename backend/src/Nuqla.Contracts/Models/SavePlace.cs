// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record SavePlace(
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("address"), JsonRequired] Address Address);
