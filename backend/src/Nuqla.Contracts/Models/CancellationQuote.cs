// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CancellationQuote(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode,
    [property: JsonPropertyName("fee"), JsonRequired] Money Fee,
    [property: JsonPropertyName("currency"), JsonRequired] string Currency,
    [property: JsonPropertyName("canCancel"), JsonRequired] bool CanCancel,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("tripVersion"), JsonRequired] long TripVersion,
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("reason"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason = null);
