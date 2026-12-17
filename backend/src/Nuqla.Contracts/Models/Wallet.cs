// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Wallet(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("available"), JsonRequired] Money Available,
    [property: JsonPropertyName("held"), JsonRequired] Money Held,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("updatedAt"), JsonRequired] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("mode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mode = null);
