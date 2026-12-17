// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Withdrawal(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null,
    [property: JsonPropertyName("captainName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CaptainName = null,
    [property: JsonPropertyName("providerName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProviderName = null,
    [property: JsonPropertyName("maskedAccount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MaskedAccount = null,
    [property: JsonPropertyName("createdAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? CreatedAt = null);
