// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TripFinancialSummary(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("fare"), JsonRequired] Money Fare,
    [property: JsonPropertyName("commission"), JsonRequired] Money Commission,
    [property: JsonPropertyName("netEarnings"), JsonRequired] Money NetEarnings,
    [property: JsonPropertyName("cashCollected"), JsonRequired] Money CashCollected,
    [property: JsonPropertyName("distanceMeters"), JsonRequired] long DistanceMeters,
    [property: JsonPropertyName("durationSeconds"), JsonRequired] int DurationSeconds);
