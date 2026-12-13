// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Profile(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("fullName"), JsonRequired] string FullName,
    [property: JsonPropertyName("phone"), JsonRequired] string Phone,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("email"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Email = null,
    [property: JsonPropertyName("emergencyPhone"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EmergencyPhone = null,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null);
