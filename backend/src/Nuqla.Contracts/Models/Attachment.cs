// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Attachment(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("fileName"), JsonRequired] string FileName,
    [property: JsonPropertyName("contentType"), JsonRequired] string ContentType,
    [property: JsonPropertyName("sizeBytes"), JsonRequired] long SizeBytes);
