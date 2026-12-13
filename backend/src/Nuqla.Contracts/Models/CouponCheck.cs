// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CouponCheck(
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("quoteId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? QuoteId = null);
