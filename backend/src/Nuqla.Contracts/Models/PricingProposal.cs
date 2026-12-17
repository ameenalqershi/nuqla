// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PricingProposal(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("requesterId"), JsonRequired] Guid RequesterId,
    [property: JsonPropertyName("input"), JsonRequired] PricingRuleInput Input,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("requesterName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RequesterName = null);
