// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record OtpChallenge(
    [property: JsonPropertyName("challengeId"), JsonRequired] Guid ChallengeId,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("resendAfter"), JsonRequired] DateTimeOffset ResendAfter);
