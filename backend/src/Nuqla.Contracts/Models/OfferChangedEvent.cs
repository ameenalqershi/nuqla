// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record OfferChangedEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("offerId"), JsonRequired] Guid OfferId,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt);
