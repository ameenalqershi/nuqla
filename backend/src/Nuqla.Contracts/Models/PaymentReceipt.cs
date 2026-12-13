// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PaymentReceipt(
    [property: JsonPropertyName("paymentId"), JsonRequired] Guid PaymentId,
    [property: JsonPropertyName("reference"), JsonRequired] string Reference,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("fee"), JsonRequired] Money Fee,
    [property: JsonPropertyName("total"), JsonRequired] Money Total,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("occurredAt"), JsonRequired] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("providerName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProviderName = null);
