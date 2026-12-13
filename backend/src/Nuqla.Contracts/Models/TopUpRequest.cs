// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TopUpRequest(
    [property: JsonPropertyName("quoteId"), JsonRequired] Guid QuoteId);
