// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ServiceStatus(
    [property: JsonPropertyName("serviceName"), JsonRequired] string ServiceName,
    [property: JsonPropertyName("status"), JsonRequired] string Status);
