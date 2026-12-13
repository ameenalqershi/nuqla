// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PlaceQuery(
    [property: JsonPropertyName("query"), JsonRequired] string Query,
    [property: JsonPropertyName("near"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? Near = null);
