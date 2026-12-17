// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record BookingRequest(
    [property: JsonPropertyName("quoteId"), JsonRequired] Guid QuoteId,
    [property: JsonPropertyName("paymentMethodId"), JsonRequired] Guid PaymentMethodId,
    [property: JsonPropertyName("pickup"), JsonRequired] Address Pickup,
    [property: JsonPropertyName("destination"), JsonRequired] Address Destination,
    [property: JsonPropertyName("couponCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CouponCode = null,
    [property: JsonPropertyName("couponDiscount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? CouponDiscount = null);
