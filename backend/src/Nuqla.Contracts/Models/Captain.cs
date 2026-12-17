// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Captain(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("fullName"), JsonRequired] string FullName,
    [property: JsonPropertyName("phone"), JsonRequired] string Phone,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("availability"), JsonRequired] string Availability,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("vehicle"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Vehicle? Vehicle = null,
    [property: JsonPropertyName("rating"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Rating = null,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null,
    [property: JsonPropertyName("referenceNumber"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReferenceNumber = null,
    [property: JsonPropertyName("homeward"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HomewardMode? Homeward = null,
    [property: JsonPropertyName("breakUntil"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? BreakUntil = null,
    [property: JsonPropertyName("resumeMode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ResumeMode = null);
