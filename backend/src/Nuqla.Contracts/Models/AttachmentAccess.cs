// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record AttachmentAccess(
    [property: JsonPropertyName("url"), JsonRequired] string Url,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt);
