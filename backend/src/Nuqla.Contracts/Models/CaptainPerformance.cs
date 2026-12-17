// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CaptainPerformance(
    [property: JsonPropertyName("todayTrips"), JsonRequired] int TodayTrips,
    [property: JsonPropertyName("todayNet"), JsonRequired] Money TodayNet,
    [property: JsonPropertyName("daily"), JsonRequired] IReadOnlyList<Metric> Daily,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To,
    [property: JsonPropertyName("rating"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Rating = null,
    [property: JsonPropertyName("acceptanceBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AcceptanceBasisPoints = null,
    [property: JsonPropertyName("cancellationBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CancellationBasisPoints = null,
    [property: JsonPropertyName("completionBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CompletionBasisPoints = null,
    [property: JsonPropertyName("acceptanceChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AcceptanceChangeBasisPoints = null,
    [property: JsonPropertyName("cancellationChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CancellationChangeBasisPoints = null,
    [property: JsonPropertyName("tier"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Tier = null,
    [property: JsonPropertyName("tierTrips"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TierTrips = null,
    [property: JsonPropertyName("nextTierTrips"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? NextTierTrips = null);
