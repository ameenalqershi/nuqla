// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record LocationUpdate(
    [property: JsonPropertyName("point"), JsonRequired] GeoPoint Point,
    [property: JsonPropertyName("recordedAt"), JsonRequired] DateTimeOffset RecordedAt,
    [property: JsonPropertyName("accuracyMeters"), JsonRequired] double AccuracyMeters,
    [property: JsonPropertyName("sequence"), JsonRequired] long Sequence,
    [property: JsonPropertyName("headingDegrees"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? HeadingDegrees = null,
    [property: JsonPropertyName("speedMetersPerSecond"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? SpeedMetersPerSecond = null);
