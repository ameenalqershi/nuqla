// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TripAction(
    [property: JsonPropertyName("action"), JsonRequired] string Action,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null,
    [property: JsonPropertyName("startCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StartCode = null,
    [property: JsonPropertyName("captainId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CaptainId = null,
    [property: JsonPropertyName("cancellationQuoteId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CancellationQuoteId = null);
