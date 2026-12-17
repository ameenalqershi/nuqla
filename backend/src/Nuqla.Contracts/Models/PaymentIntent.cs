// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PaymentIntent(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("reference"), JsonRequired] string Reference,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("updatedAt"), JsonRequired] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("checkoutUrl"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CheckoutUrl = null,
    [property: JsonPropertyName("failureCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FailureCode = null,
    [property: JsonPropertyName("fee"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Fee = null,
    [property: JsonPropertyName("total"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Total = null,
    [property: JsonPropertyName("providerName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProviderName = null,
    [property: JsonPropertyName("kind"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Kind = null,
    [property: JsonPropertyName("tripId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TripId = null,
    [property: JsonPropertyName("refunded"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Refunded = null);
