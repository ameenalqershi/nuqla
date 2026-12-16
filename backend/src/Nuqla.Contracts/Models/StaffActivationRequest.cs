// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record StaffActivationRequest(
    [property: JsonPropertyName("email"), JsonRequired] string Email,
    [property: JsonPropertyName("activationCode"), JsonRequired] string ActivationCode,
    [property: JsonPropertyName("password"), JsonRequired] string Password);
