// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PaymentProviderStatus(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("mode"), JsonRequired] string Mode,
    [property: JsonPropertyName("successBasisPoints"), JsonRequired] int SuccessBasisPoints,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("lastReconciledAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? LastReconciledAt = null);
