// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PricingRuleInput(
    [property: JsonPropertyName("baseFare"), JsonRequired] Money BaseFare,
    [property: JsonPropertyName("perKm"), JsonRequired] Money PerKm,
    [property: JsonPropertyName("perMinute"), JsonRequired] Money PerMinute,
    [property: JsonPropertyName("minimumFare"), JsonRequired] Money MinimumFare,
    [property: JsonPropertyName("waitingPerMinute"), JsonRequired] Money WaitingPerMinute,
    [property: JsonPropertyName("peakMultiplierBasisPoints"), JsonRequired] int PeakMultiplierBasisPoints,
    [property: JsonPropertyName("commissionBasisPoints"), JsonRequired] int CommissionBasisPoints,
    [property: JsonPropertyName("effectiveFrom"), JsonRequired] DateTimeOffset EffectiveFrom,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled);
