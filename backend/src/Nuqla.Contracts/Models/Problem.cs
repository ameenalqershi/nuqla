// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Problem(
    [property: JsonPropertyName("type"), JsonRequired] string Type,
    [property: JsonPropertyName("title"), JsonRequired] string Title,
    [property: JsonPropertyName("status"), JsonRequired] int Status,
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("traceId"), JsonRequired] string TraceId,
    [property: JsonPropertyName("detail"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Detail = null,
    [property: JsonPropertyName("instance"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Instance = null,
    [property: JsonPropertyName("fieldErrors"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FieldError>? FieldErrors = null,
    [property: JsonPropertyName("retryAfterSeconds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RetryAfterSeconds = null);
