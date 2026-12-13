// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record FareQuote(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("categoryId"), JsonRequired] Guid CategoryId,
    [property: JsonPropertyName("categoryName"), JsonRequired] string CategoryName,
    [property: JsonPropertyName("seats"), JsonRequired] int Seats,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("distanceMeters"), JsonRequired] long DistanceMeters,
    [property: JsonPropertyName("durationSeconds"), JsonRequired] int DurationSeconds,
    [property: JsonPropertyName("pickupEtaMinSeconds"), JsonRequired] int PickupEtaMinSeconds,
    [property: JsonPropertyName("pickupEtaMaxSeconds"), JsonRequired] int PickupEtaMaxSeconds,
    [property: JsonPropertyName("available"), JsonRequired] bool Available,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("tariffVersion"), JsonRequired] long TariffVersion);
