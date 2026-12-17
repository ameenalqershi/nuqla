// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PayoutMethod(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("providerId"), JsonRequired] Guid ProviderId,
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("maskedAccount"), JsonRequired] string MaskedAccount,
    [property: JsonPropertyName("active"), JsonRequired] bool Active,
    [property: JsonPropertyName("version"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Version = null);
