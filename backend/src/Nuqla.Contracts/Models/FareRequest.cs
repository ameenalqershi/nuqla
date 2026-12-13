// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record FareRequest(
    [property: JsonPropertyName("pickup"), JsonRequired] Address Pickup,
    [property: JsonPropertyName("destination"), JsonRequired] Address Destination,
    [property: JsonPropertyName("categoryId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CategoryId = null,
    [property: JsonPropertyName("couponCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CouponCode = null);
