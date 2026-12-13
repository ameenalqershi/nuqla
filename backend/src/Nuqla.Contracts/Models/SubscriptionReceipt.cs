// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record SubscriptionReceipt(
    [property: JsonPropertyName("streamId"), JsonRequired] string StreamId,
    [property: JsonPropertyName("sequence"), JsonRequired] long Sequence,
    [property: JsonPropertyName("resourceVersion"), JsonRequired] long ResourceVersion);
