// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Setting(
    [property: JsonPropertyName("key"), JsonRequired] string Key,
    [property: JsonPropertyName("value"), JsonRequired] string Value,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("pendingValue"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PendingValue = null,
    [property: JsonPropertyName("pendingByName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PendingByName = null,
    [property: JsonPropertyName("pendingMine"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? PendingMine = null,
    [property: JsonPropertyName("pendingExpiresAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PendingExpiresAt = null);
