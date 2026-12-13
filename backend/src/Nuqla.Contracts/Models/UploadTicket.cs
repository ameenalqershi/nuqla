// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record UploadTicket(
    [property: JsonPropertyName("uploadId"), JsonRequired] Guid UploadId,
    [property: JsonPropertyName("uploadUrl"), JsonRequired] string UploadUrl,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("method"), JsonRequired] string Method,
    [property: JsonPropertyName("contentType"), JsonRequired] string ContentType,
    [property: JsonPropertyName("requiredHeaders"), JsonRequired] IReadOnlyList<UploadHeader> RequiredHeaders);
