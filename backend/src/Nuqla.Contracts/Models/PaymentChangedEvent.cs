// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PaymentChangedEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("paymentId"), JsonRequired] Guid PaymentId,
    [property: JsonPropertyName("status"), JsonRequired] string Status);
