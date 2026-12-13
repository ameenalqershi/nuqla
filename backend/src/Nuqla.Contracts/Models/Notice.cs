// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Notice(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("title"), JsonRequired] string Title,
    [property: JsonPropertyName("body"), JsonRequired] string Body,
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("createdAt"), JsonRequired] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("readAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ReadAt = null,
    [property: JsonPropertyName("resourceId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ResourceId = null,
    [property: JsonPropertyName("resourceKind"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ResourceKind = null);
