// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record SettingInput(
    [property: JsonPropertyName("value"), JsonRequired] string Value,
    [property: JsonPropertyName("approve"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Approve = null);
