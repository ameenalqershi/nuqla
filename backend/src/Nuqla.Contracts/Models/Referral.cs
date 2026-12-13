// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Referral(
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("shareUrl"), JsonRequired] string ShareUrl);
