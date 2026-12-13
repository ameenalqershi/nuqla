// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record AdminLogin(
    [property: JsonPropertyName("email"), JsonRequired] string Email,
    [property: JsonPropertyName("password"), JsonRequired] string Password,
    [property: JsonPropertyName("otpCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OtpCode = null);
