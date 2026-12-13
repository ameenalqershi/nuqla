// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record DispatchCandidate(
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("displayName"), JsonRequired] string DisplayName,
    [property: JsonPropertyName("pickupEtaSeconds"), JsonRequired] int PickupEtaSeconds,
    [property: JsonPropertyName("pickupDistanceMeters"), JsonRequired] long PickupDistanceMeters,
    [property: JsonPropertyName("available"), JsonRequired] bool Available,
    [property: JsonPropertyName("rating"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Rating = null);
