// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record NoticeInput(
    [property: JsonPropertyName("title"), JsonRequired] string Title,
    [property: JsonPropertyName("body"), JsonRequired] string Body,
    [property: JsonPropertyName("audience"), JsonRequired] string Audience,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null,
    [property: JsonPropertyName("scheduledAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ScheduledAt = null);
