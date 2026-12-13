// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TransferQuote(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("recipientDisplayName"), JsonRequired] string RecipientDisplayName,
    [property: JsonPropertyName("maskedRecipient"), JsonRequired] string MaskedRecipient,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("fee"), JsonRequired] Money Fee,
    [property: JsonPropertyName("total"), JsonRequired] Money Total,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt);
