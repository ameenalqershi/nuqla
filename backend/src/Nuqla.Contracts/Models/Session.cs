// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Session(
    [property: JsonPropertyName("accessToken"), JsonRequired] string AccessToken,
    [property: JsonPropertyName("refreshToken"), JsonRequired] string RefreshToken,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("actorId"), JsonRequired] Guid ActorId,
    [property: JsonPropertyName("role"), JsonRequired] string Role,
    [property: JsonPropertyName("permissions"), JsonRequired] IReadOnlyList<string> Permissions);
