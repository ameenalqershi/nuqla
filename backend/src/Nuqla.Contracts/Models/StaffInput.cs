// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record StaffInput(
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("email"), JsonRequired] string Email,
    [property: JsonPropertyName("roleId"), JsonRequired] Guid RoleId,
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId,
    [property: JsonPropertyName("active"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Active = null,
    [property: JsonPropertyName("resetAccess"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? ResetAccess = null);
