// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ShiftSummary(
    [property: JsonPropertyName("tripCount"), JsonRequired] int TripCount,
    [property: JsonPropertyName("onlineMinutes"), JsonRequired] int OnlineMinutes,
    [property: JsonPropertyName("earnings"), JsonRequired] Money Earnings,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To);
