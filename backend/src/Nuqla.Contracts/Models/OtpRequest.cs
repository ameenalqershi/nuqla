// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record OtpRequest(
    [property: JsonPropertyName("phone"), JsonRequired] string Phone,
    [property: JsonPropertyName("purpose"), JsonRequired] string Purpose,
    [property: JsonPropertyName("role"), JsonRequired] string Role);
