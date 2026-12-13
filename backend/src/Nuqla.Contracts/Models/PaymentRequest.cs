// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PaymentRequest(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("paymentMethodId"), JsonRequired] Guid PaymentMethodId,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount);
