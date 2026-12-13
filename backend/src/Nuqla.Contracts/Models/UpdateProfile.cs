// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record UpdateProfile(
    [property: JsonPropertyName("fullName"), JsonRequired] string FullName,
    [property: JsonPropertyName("email"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Email = null,
    [property: JsonPropertyName("emergencyPhone"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EmergencyPhone = null);
