// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record FareOptions(
    [property: JsonPropertyName("quotes"), JsonRequired] IReadOnlyList<FareQuote> Quotes,
    [property: JsonPropertyName("route"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RouteGeometry? Route = null);
