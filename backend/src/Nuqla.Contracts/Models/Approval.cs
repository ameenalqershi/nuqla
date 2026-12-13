// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Approval(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("actionType"), JsonRequired] string ActionType,
    [property: JsonPropertyName("resourceId"), JsonRequired] Guid ResourceId,
    [property: JsonPropertyName("requesterId"), JsonRequired] Guid RequesterId,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("commandDigest"), JsonRequired] string CommandDigest,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("resourceVersion"), JsonRequired] long ResourceVersion,
    [property: JsonPropertyName("referenceNumber"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReferenceNumber = null,
    [property: JsonPropertyName("amount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Amount = null);
