// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record FileUploadRequest(
    [property: JsonPropertyName("fileName"), JsonRequired] string FileName,
    [property: JsonPropertyName("contentType"), JsonRequired] string ContentType,
    [property: JsonPropertyName("sizeBytes"), JsonRequired] long SizeBytes,
    [property: JsonPropertyName("sha256"), JsonRequired] string Sha256,
    [property: JsonPropertyName("purpose"), JsonRequired] string Purpose);
