// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PayoutMethodInput(
    [property: JsonPropertyName("providerId"), JsonRequired] Guid ProviderId,
    [property: JsonPropertyName("accountPhone"), JsonRequired] string AccountPhone);
