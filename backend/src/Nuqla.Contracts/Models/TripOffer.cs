// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TripOffer(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("pickup"), JsonRequired] Address Pickup,
    [property: JsonPropertyName("destination"), JsonRequired] Address Destination,
    [property: JsonPropertyName("categoryName"), JsonRequired] string CategoryName,
    [property: JsonPropertyName("pickupDistanceMeters"), JsonRequired] long PickupDistanceMeters,
    [property: JsonPropertyName("pickupEtaSeconds"), JsonRequired] int PickupEtaSeconds,
    [property: JsonPropertyName("estimatedEarnings"), JsonRequired] Money EstimatedEarnings,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("version"), JsonRequired] long Version);
