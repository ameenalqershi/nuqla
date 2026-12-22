// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record OperationsDashboard(
    [property: JsonPropertyName("cityName"), JsonRequired] string CityName,
    [property: JsonPropertyName("generatedAt"), JsonRequired] DateTimeOffset GeneratedAt,
    [property: JsonPropertyName("todayTrips"), JsonRequired] int TodayTrips,
    [property: JsonPropertyName("todayRevenue"), JsonRequired] Money TodayRevenue,
    [property: JsonPropertyName("availableCaptains"), JsonRequired] int AvailableCaptains,
    [property: JsonPropertyName("pendingTrips"), JsonRequired] int PendingTrips,
    [property: JsonPropertyName("openAlerts"), JsonRequired] int OpenAlerts,
    [property: JsonPropertyName("pendingCaptainReviews"), JsonRequired] int PendingCaptainReviews,
    [property: JsonPropertyName("daily"), JsonRequired] IReadOnlyList<DailyEarnings> Daily,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null,
    [property: JsonPropertyName("tripChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TripChangeBasisPoints = null,
    [property: JsonPropertyName("revenueChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RevenueChangeBasisPoints = null);
