namespace Nuqla.Domain.Reporting;

/// <summary>Server-owned trip projection; only actual final fares and measured pickup duration
/// are supplied by the source. A null observation is not treated as a zero observation.</summary>
public sealed record TripReportFact(Guid Id, DateTimeOffset BookedAt, string Status,
    Guid? ZoneId, Guid? CityId, string? CityName, Guid? CategoryId, Guid? PaymentMethodId,
    int? PickupSeconds, long? FinalFareMinor, string? Currency);

public sealed record TripMetrics(int Total, int Completed, int CompletedBasisPoints,
    int Cancelled, int CancelledBasisPoints, int AveragePickupSeconds,
    long AverageFareMinor, string Currency, string? TopCityName);

public static class TripMetricCalculator
{
    /// <summary>Counts by booking date; no-show is separate from cancelled. Rates use all selected
    /// bookings as denominator. Means use observed values only. Top city is by booking count,
    /// ties by city ID. No mixing currencies or estimated fares.</summary>
    public static TripMetrics Calculate(ReportSelection selection, IEnumerable<TripReportFact> facts, string currency)
    {
        if (selection.Kind != "trips") throw new ArgumentException("Trip report required.", nameof(selection));
        if (currency is null || currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z'))
            throw new ArgumentException("Explicit currency required.", nameof(currency));
        var selected = facts.Where(f => selection.Includes(f.BookedAt) &&
            (selection.ZoneId is null || f.ZoneId == selection.ZoneId) &&
            (selection.CityId is null || f.CityId == selection.CityId) &&
            (selection.CategoryId is null || f.CategoryId == selection.CategoryId) &&
            (selection.PaymentMethodId is null || f.PaymentMethodId == selection.PaymentMethodId) &&
            (selection.Status is null || f.Status == selection.Status)).ToArray();
        if (selected.Any(f => f.Id == Guid.Empty || !ReportSelection.IsTripStatus(f.Status) ||
            f.PickupSeconds < 0 || f.FinalFareMinor < 0 ||
            // Nothing is final before the trip is completed, and no captain has arrived in these states.
            (f.FinalFareMinor.HasValue && f.Status != "completed") ||
            (f.PickupSeconds.HasValue && f.Status is "searching" or "assigned" or "arriving") ||
            (f.FinalFareMinor.HasValue && f.Currency != currency)) ||
            selected.Select(f => f.Id).Distinct().Count() != selected.Length)
            throw new InvalidOperationException("Inconsistent trip report facts.");

        var total = selected.Length;
        var completed = selected.Count(f => f.Status == "completed");
        var cancelled = selected.Count(f => f.Status == "cancelled");
        var pickup = selected.Where(f => f.PickupSeconds.HasValue).Select(f => (decimal)f.PickupSeconds!.Value).ToArray();
        var fares = selected.Where(f => f.Status == "completed" && f.FinalFareMinor.HasValue)
            .Select(f => (decimal)f.FinalFareMinor!.Value).ToArray();
        var top = selected.Where(f => f.CityId.HasValue && !string.IsNullOrWhiteSpace(f.CityName))
            .GroupBy(f => f.CityId!.Value).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => g.Select(f => f.CityName!).Order(StringComparer.Ordinal).First()).FirstOrDefault();

        return new(total, completed, Rate(completed, total), cancelled, Rate(cancelled, total),
            pickup.Length == 0 ? 0 : (int)Round(pickup.Average()),
            fares.Length == 0 ? 0 : (long)Round(fares.Average()), currency, top);
    }

    private static int Rate(int count, int total) => total == 0 ? 0 : (int)Round(10000m * count / total);
    private static decimal Round(decimal value) => decimal.Round(value, 0, MidpointRounding.AwayFromZero);
}
