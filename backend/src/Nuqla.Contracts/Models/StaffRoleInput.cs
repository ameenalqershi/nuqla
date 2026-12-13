// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record StaffRoleInput(
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("permissions"), JsonRequired] IReadOnlyList<string> Permissions);
