// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record UploadState(
    [property: JsonPropertyName("uploadId"), JsonRequired] Guid UploadId,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("attachmentId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AttachmentId = null,
    [property: JsonPropertyName("failureCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FailureCode = null);
