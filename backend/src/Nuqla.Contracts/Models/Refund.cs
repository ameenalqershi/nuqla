// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Refund(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("paymentId"), JsonRequired] Guid PaymentId,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode,
    [property: JsonPropertyName("tripId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TripId = null,
    [property: JsonPropertyName("refundMethod"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RefundMethod = null,
    [property: JsonPropertyName("requesterId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RequesterId = null,
    [property: JsonPropertyName("createdAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? CreatedAt = null);
