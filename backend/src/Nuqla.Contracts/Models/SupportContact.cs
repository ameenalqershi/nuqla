// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record SupportContact(
    [property: JsonPropertyName("phone"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Phone = null,
    [property: JsonPropertyName("uri"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Uri = null);
