// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record DailyEarnings(
    [property: JsonPropertyName("day"), JsonRequired] string Day,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("trips"), JsonRequired] int Trips,
    [property: JsonPropertyName("onlineMinutes"), JsonRequired] int OnlineMinutes);
