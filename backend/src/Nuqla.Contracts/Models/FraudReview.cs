// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record FraudReview(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("reference"), JsonRequired] string Reference,
    [property: JsonPropertyName("alertType"), JsonRequired] string AlertType,
    [property: JsonPropertyName("paymentId"), JsonRequired] Guid PaymentId,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("accountReference"), JsonRequired] string AccountReference,
    [property: JsonPropertyName("evidenceSummary"), JsonRequired] string EvidenceSummary,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("accountId"), JsonRequired] Guid AccountId,
    [property: JsonPropertyName("accountRole"), JsonRequired] string AccountRole,
    [property: JsonPropertyName("createdAt"), JsonRequired] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null,
    [property: JsonPropertyName("decidedAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? DecidedAt = null);
