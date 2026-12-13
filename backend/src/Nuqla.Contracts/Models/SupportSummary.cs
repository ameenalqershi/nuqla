// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record SupportSummary(
    [property: JsonPropertyName("closedThisWeek"), JsonRequired] int ClosedThisWeek);
