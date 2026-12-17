// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ZoneChangeRequest(
    [property: JsonPropertyName("input"), JsonRequired] ZoneInput Input,
    [property: JsonPropertyName("zoneId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ZoneId = null,
    [property: JsonPropertyName("zoneVersion"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ZoneVersion = null);
