// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PricingRule(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("zoneId"), JsonRequired] Guid ZoneId,
    [property: JsonPropertyName("categoryId"), JsonRequired] Guid CategoryId,
    [property: JsonPropertyName("baseFare"), JsonRequired] Money BaseFare,
    [property: JsonPropertyName("perKm"), JsonRequired] Money PerKm,
    [property: JsonPropertyName("perMinute"), JsonRequired] Money PerMinute,
    [property: JsonPropertyName("minimumFare"), JsonRequired] Money MinimumFare,
    [property: JsonPropertyName("commissionBasisPoints"), JsonRequired] int CommissionBasisPoints,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("waitingPerMinute"), JsonRequired] Money WaitingPerMinute,
    [property: JsonPropertyName("peakMultiplierBasisPoints"), JsonRequired] int PeakMultiplierBasisPoints,
    [property: JsonPropertyName("effectiveFrom"), JsonRequired] DateTimeOffset EffectiveFrom,
    [property: JsonPropertyName("pendingChange"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PricingProposal? PendingChange = null,
    [property: JsonPropertyName("zoneName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ZoneName = null);
