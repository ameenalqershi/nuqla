// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Reconciliation(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("providerName"), JsonRequired] string ProviderName,
    [property: JsonPropertyName("internalReference"), JsonRequired] string InternalReference,
    [property: JsonPropertyName("providerReference"), JsonRequired] string ProviderReference,
    [property: JsonPropertyName("internalAmount"), JsonRequired] Money InternalAmount,
    [property: JsonPropertyName("providerAmount"), JsonRequired] Money ProviderAmount,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version);
