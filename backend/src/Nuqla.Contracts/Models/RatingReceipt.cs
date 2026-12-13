// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record RatingReceipt(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("score"), JsonRequired] int Score,
    [property: JsonPropertyName("tipPayment"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PaymentIntent? TipPayment = null);
