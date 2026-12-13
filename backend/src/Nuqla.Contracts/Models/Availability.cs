// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Availability(
    [property: JsonPropertyName("state"), JsonRequired] string State,
    [property: JsonPropertyName("homeDestination"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? HomeDestination = null,
    [property: JsonPropertyName("breakUntil"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? BreakUntil = null,
    [property: JsonPropertyName("homewardUntil"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? HomewardUntil = null,
    [property: JsonPropertyName("resumeMode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ResumeMode = null);
