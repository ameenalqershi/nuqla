// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record DeletionReceipt(
    [property: JsonPropertyName("requestId"), JsonRequired] Guid RequestId,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("requestedAt"), JsonRequired] DateTimeOffset RequestedAt);
