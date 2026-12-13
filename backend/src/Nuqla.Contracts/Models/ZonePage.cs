// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ZonePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Zone> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);
