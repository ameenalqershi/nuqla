// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PhoneChangeConfirmation(
    [property: JsonPropertyName("challengeId"), JsonRequired] Guid ChallengeId,
    [property: JsonPropertyName("code"), JsonRequired] string Code);
