// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record DispatchRule(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("radiusMeters"), JsonRequired] int RadiusMeters,
    [property: JsonPropertyName("offerTimeoutSeconds"), JsonRequired] int OfferTimeoutSeconds,
    [property: JsonPropertyName("maxAttempts"), JsonRequired] int MaxAttempts,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("etaWeightBasisPoints"), JsonRequired] int EtaWeightBasisPoints,
    [property: JsonPropertyName("distanceWeightBasisPoints"), JsonRequired] int DistanceWeightBasisPoints,
    [property: JsonPropertyName("ratingWeightBasisPoints"), JsonRequired] int RatingWeightBasisPoints,
    [property: JsonPropertyName("fairnessWeightBasisPoints"), JsonRequired] int FairnessWeightBasisPoints);
