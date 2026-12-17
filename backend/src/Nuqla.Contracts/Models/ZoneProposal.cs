// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ZoneProposal(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("requesterId"), JsonRequired] Guid RequesterId,
    [property: JsonPropertyName("input"), JsonRequired] ZoneInput Input,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("zoneId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ZoneId = null,
    [property: JsonPropertyName("zoneVersion"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ZoneVersion = null,
    [property: JsonPropertyName("requesterName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RequesterName = null);
