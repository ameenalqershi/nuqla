// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PaymentMethod(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("providerId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ProviderId = null,
    [property: JsonPropertyName("providerName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProviderName = null);
