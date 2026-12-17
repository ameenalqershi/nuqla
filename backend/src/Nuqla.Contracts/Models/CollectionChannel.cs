// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CollectionChannel(
    [property: JsonPropertyName("method"), JsonRequired] string Method,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("beneficiary"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Beneficiary = null,
    [property: JsonPropertyName("account"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Account = null,
    [property: JsonPropertyName("address"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Address = null,
    [property: JsonPropertyName("hours"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Hours = null);
