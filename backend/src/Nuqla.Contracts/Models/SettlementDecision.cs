// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record SettlementDecision(
    [property: JsonPropertyName("decision"), JsonRequired] string Decision,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null,
    [property: JsonPropertyName("payoutMethodId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PayoutMethodId = null,
    [property: JsonPropertyName("externalReference"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExternalReference = null,
    [property: JsonPropertyName("collectionMethod"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CollectionMethod = null);
