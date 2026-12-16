// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Staff(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("username"), JsonRequired] string Username,
    [property: JsonPropertyName("permissions"), JsonRequired] IReadOnlyList<string> Permissions,
    [property: JsonPropertyName("active"), JsonRequired] bool Active,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("email"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Email = null,
    [property: JsonPropertyName("roleId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RoleId = null,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null,
    [property: JsonPropertyName("activationCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ActivationCode = null,
    [property: JsonPropertyName("activationExpiresAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ActivationExpiresAt = null);
