// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record NoticePreview(
    [property: JsonPropertyName("recipientCount"), JsonRequired] int RecipientCount,
    [property: JsonPropertyName("audience"), JsonRequired] string Audience,
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null,
    [property: JsonPropertyName("scheduledAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ScheduledAt = null);
