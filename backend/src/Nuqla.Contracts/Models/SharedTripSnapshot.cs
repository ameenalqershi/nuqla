// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record SharedTripSnapshot(
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("updatedAt"), JsonRequired] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("location"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? Location = null,
    [property: JsonPropertyName("destination"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? Destination = null,
    [property: JsonPropertyName("etaSeconds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? EtaSeconds = null);
