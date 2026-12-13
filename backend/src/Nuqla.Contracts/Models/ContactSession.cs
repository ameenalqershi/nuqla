// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ContactSession(
    [property: JsonPropertyName("contactUri"), JsonRequired] string ContactUri,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt);
