// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record RefundRequest(
    [property: JsonPropertyName("paymentId"), JsonRequired] Guid PaymentId,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode,
    [property: JsonPropertyName("refundMethod"), JsonRequired] string RefundMethod);
