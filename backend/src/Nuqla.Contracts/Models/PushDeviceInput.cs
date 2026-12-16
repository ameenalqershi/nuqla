// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PushDeviceInput(
    [property: JsonPropertyName("token"), JsonRequired] string Token,
    [property: JsonPropertyName("platform"), JsonRequired] string Platform);
