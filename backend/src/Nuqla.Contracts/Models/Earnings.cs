// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Earnings(
    [property: JsonPropertyName("gross"), JsonRequired] Money Gross,
    [property: JsonPropertyName("commission"), JsonRequired] Money Commission,
    [property: JsonPropertyName("net"), JsonRequired] Money Net,
    [property: JsonPropertyName("trips"), JsonRequired] int Trips,
    [property: JsonPropertyName("onlineMinutes"), JsonRequired] int OnlineMinutes,
    [property: JsonPropertyName("daily"), JsonRequired] IReadOnlyList<DailyEarnings> Daily,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To,
    [property: JsonPropertyName("netChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? NetChangeBasisPoints = null,
    [property: JsonPropertyName("tripsChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TripsChangeBasisPoints = null);
