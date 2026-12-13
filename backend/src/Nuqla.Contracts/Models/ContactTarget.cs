// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ContactTarget(
    [property: JsonPropertyName("party"), JsonRequired] string Party);
