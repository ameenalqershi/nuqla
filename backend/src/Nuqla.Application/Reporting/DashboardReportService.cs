using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Nuqla.Application.Administration;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.Application.Reporting;

// Projection ports must enforce current actor/session and operation scope, including
// default city resolution. Return null for absent or incomplete sources, never placeholders.
public interface IDashboardReportSource
{
    Task<DashboardFacts?> DashboardAsync(AuthenticatedActor actor, CancellationToken ct);
    Task<AnalyticsFacts?> AnalyticsAsync(AuthenticatedActor actor, Guid? cityId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct);
    Task<ReportSummary?> SummaryAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct);
    Task<ForecastFacts?> ForecastAsync(AuthenticatedActor actor, Guid? cityId, CancellationToken ct);
    Task<IReadOnlyList<LiveEvent>?> EventsAsync(AuthenticatedActor actor, long after, int take, CancellationToken ct);
    Task<bool> IsCurrentAsync(AuthenticatedActor actor, string operation, Guid? cityId, CancellationToken ct);
    // Revalidate the exact immutable evidence from this read, including all module
    // revisions, the current session, operation and complete resource scope.
    // An unrelated newer snapshot must not validate this older snapshot.
    Task<bool> IsSnapshotCurrentAsync(AuthenticatedActor actor, ReportCompositeFence fence, CancellationToken ct);
}

public sealed record DashboardFacts(Guid CityId, string CityName, DateTimeOffset ObservedAt,
    int Trips, int PriorTrips, Money Revenue, Money PriorRevenue, int AvailableCaptains,
    int PendingTrips, int OpenAlerts, int PendingCaptainReviews, IReadOnlyList<DailyEarnings> Daily, ReportCompositeFence Fence);
public sealed record AnalyticsFacts(Guid CityId, int Trips, int Completed, int Cancelled,
    int PriorTrips, int PriorCompleted, int PriorCancelled, int WaitSeconds, int PriorWaitSeconds,
    double SatisfactionRating, IReadOnlyList<Metric> Daily, DateTimeOffset? PeakFrom, DateTimeOffset? PeakTo);

// Each historical sample is an actual demand count for the same future slot in a
// prior comparable period. The source must supply every enabled, authorized zone,
// no raw rider/captain IDs and no invented zeros. Explicit policy is mandatory.
public sealed record ForecastPolicy(int SampleCount, int TripsPerCaptainPerSlot, int LowBasisPoints,
    int HighBasisPoints, TimeSpan MaxSnapshotAge)
{
    public bool IsValid => SampleCount >= 1 && TripsPerCaptainPerSlot >= 1 &&
        LowBasisPoints >= 0 && HighBasisPoints > LowBasisPoints && MaxSnapshotAge > TimeSpan.Zero;
}
public sealed record ForecastZoneFacts(Guid ZoneId, string Name, int AvailableCaptains, int PendingTrips,
    DateTimeOffset PeakAt, IReadOnlyList<int> ComparableDemand);
public sealed record ForecastFacts(Guid CityId, DateTimeOffset ObservedAt,
    IReadOnlyList<ForecastZoneFacts> Zones, IReadOnlyList<DailyEarnings> HistoricalDaily,
    DateTimeOffset PeakFrom, DateTimeOffset PeakTo, ReportCompositeFence Fence);

public sealed class DashboardReportService(IDashboardReportSource source, IReportScope scope,
    TimeProvider clock, ForecastPolicy? forecastPolicy = null, IServiceSettings? settings = null)
{
    public async Task<OperationsDashboard> DashboardAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        const string op = "getDashboard";
        Require(actor, op);
        await Current(actor, op, null, ct);
        var f = await source.DashboardAsync(actor, ct) ?? throw Unavailable();
        if (f.CityId == Guid.Empty || string.IsNullOrWhiteSpace(f.CityName) || f.ObservedAt > clock.GetUtcNow() ||
            new[] { f.Trips, f.PriorTrips, f.AvailableCaptains, f.PendingTrips, f.OpenAlerts, f.PendingCaptainReviews }.Any(x => x < 0))
            throw Unavailable();
        var fence = f.Fence?.Validate(actor, op, f.CityId) ?? throw Unavailable();
        ValidateMoney(f.Revenue); ValidateMoney(f.PriorRevenue);
        if (f.Revenue.Currency != f.PriorRevenue.Currency) throw Unavailable();
        ValidateDaily(f.Daily, f.Revenue.Currency);
        var tripsChange = Change(f.Trips, f.PriorTrips);
        var revenueChange = Change(f.Revenue.MinorUnits, f.PriorRevenue.MinorUnits);
        await Current(actor, op, f.CityId, ct);
        if (!await source.IsSnapshotCurrentAsync(actor, fence, ct)) throw Unavailable();
        return new(f.CityId, f.CityName, f.ObservedAt, f.Trips, f.Revenue,
            f.AvailableCaptains, f.PendingTrips, f.OpenAlerts, f.PendingCaptainReviews, f.Daily, tripsChange, revenueChange);
    }

    public async Task<AnalyticsSummary> AnalyticsAsync(AuthenticatedActor actor, Guid? cityId,
        DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        const string op = "getAnalyticsSummary";
        Require(actor, op);
        if (cityId == Guid.Empty || from.HasValue != to.HasValue || (from.HasValue && from >= to))
            throw AppFault.Invalid("مرشحات التحليل غير صحيحة");
        await Current(actor, op, cityId, ct);
        var f = await source.AnalyticsAsync(actor, cityId, from, to, ct) ?? throw Unavailable();
        if (f.CityId == Guid.Empty || (cityId.HasValue && cityId != f.CityId) ||
            f.WaitSeconds < 0 || f.PriorWaitSeconds < 0 || !double.IsFinite(f.SatisfactionRating) ||
            f.SatisfactionRating is < 0 or > 5 || f.PeakFrom.HasValue != f.PeakTo.HasValue ||
            (f.PeakFrom.HasValue && f.PeakFrom >= f.PeakTo)) throw Unavailable();
        var (completion, cancellation) = Rates(f.Trips, f.Completed, f.Cancelled);
        var (priorCompletion, priorCancellation) = Rates(f.PriorTrips, f.PriorCompleted, f.PriorCancelled);
        ValidateMetrics(f.Daily);
        await Current(actor, op, f.CityId, ct);
        return new(completion, completion - priorCompletion, f.WaitSeconds,
            f.WaitSeconds - f.PriorWaitSeconds, cancellation, cancellation - priorCancellation,
            f.SatisfactionRating, f.Daily, f.PeakFrom, f.PeakTo);
    }

    public async Task<ReportSummary> SummaryAsync(AuthenticatedActor actor, ReportRequest request, CancellationToken ct)
    {
        const string op = "getReportSummary";
        Require(actor, op);
        ReportSelection selection;
        try { selection = new(request.Kind, request.From, request.To, request.ZoneId,
            request.CityId, request.CategoryId, request.PaymentMethodId, request.Status); }
        catch (ArgumentException) { throw AppFault.Invalid("مرشحات التقرير غير صحيحة"); }
        if (!await scope.AllowsAsync(actor, op, selection, ct)) throw AppFault.Forbidden();
        var f = await source.SummaryAsync(actor, selection, ct) ?? throw Unavailable();
        if (f.Kind != selection.Kind || f.From != selection.From || f.To != selection.To) throw Unavailable();
        ValidateMetrics(f.Metrics); ValidateMetrics(f.Series);
        if (!await scope.AllowsAsync(actor, op, selection, ct)) throw AppFault.Forbidden();
        return f;
    }

    public async Task<DemandForecast> ForecastAsync(AuthenticatedActor actor, Guid? cityId, CancellationToken ct)
    {
        const string op = "getDemandForecast";
        Require(actor, op);
        if (cityId == Guid.Empty) throw AppFault.Invalid("معرف المدينة غير صحيح");
        await Current(actor, op, cityId, ct);
        var policy = await settings.ApplyAsync(forecastPolicy ?? throw Unavailable(), ct);
        if (!policy.IsValid) throw Unavailable();
        var f = await source.ForecastAsync(actor, cityId, ct) ?? throw Unavailable();
        var now = clock.GetUtcNow();
        if (f.CityId == Guid.Empty || (cityId.HasValue && cityId != f.CityId) || f.ObservedAt > now ||
            now - f.ObservedAt > policy.MaxSnapshotAge || f.PeakFrom < now || f.PeakTo <= f.PeakFrom ||
            f.Zones.Count == 0 || f.Zones.Select(z => z.ZoneId).Distinct().Count() != f.Zones.Count) throw Unavailable();
        if (f.Zones.Count > 10000) throw Unavailable();
        var fence = f.Fence?.Validate(actor, op, f.CityId, f.Zones.Select(z => z.ZoneId)) ?? throw Unavailable();
        ValidateDaily(f.HistoricalDaily, null);
        var current = new List<ZoneDemand>();
        var forecasts = new List<ForecastZone>();
        long recommendation = 0;
        foreach (var z in f.Zones)
        {
            if (z.ZoneId == Guid.Empty || string.IsNullOrWhiteSpace(z.Name) || z.AvailableCaptains < 0 ||
                z.PendingTrips < 0 || z.ComparableDemand.Count != policy.SampleCount ||
                z.ComparableDemand.Any(x => x < 0) || z.PeakAt < f.PeakFrom || z.PeakAt >= f.PeakTo)
                throw Unavailable();
            // Explicit simple baseline: mean historical comparable-slot demand.
            // Capacity assumes the configured trips/captain/slot; no GPS inference.
            var mean = z.ComparableDemand.Average(x => (decimal)x);
            var required = decimal.Ceiling(mean / policy.TripsPerCaptainPerSlot);
            recommendation += (long)required;
            if (recommendation > int.MaxValue) throw Unavailable();
            current.Add(new(z.ZoneId, z.Name, Demand(z.PendingTrips, z.AvailableCaptains, policy),
                z.AvailableCaptains, z.PendingTrips));
            forecasts.Add(new(z.ZoneId, z.Name, Demand(mean, z.AvailableCaptains, policy), z.PeakAt));
        }
        await Current(actor, op, f.CityId, ct);
        if (!await source.IsSnapshotCurrentAsync(actor, fence, ct) ||
            clock.GetUtcNow() - f.ObservedAt > policy.MaxSnapshotAge ||
            f.PeakFrom < clock.GetUtcNow()) throw Unavailable();
        return new(f.CityId, current, (int)recommendation, now, forecasts, f.HistoricalDaily, f.PeakFrom, f.PeakTo);
    }

    public async Task<LiveEventPage> EventsAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        const string op = "listEvents";
        Require(actor, op);
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        await Current(actor, op, null, ct);
        // Cursor is a navigation boundary, not an access token. Source must reauthorize
        // every event before applying sequence-based pagination.
        var binding = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{actor.Id:N}:{actor.SessionId:N}:{op}")));
        long after = 0;
        if (cursor is not null)
        {
            if (cursor.Length > 84) throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            var parts = cursor.Split('.');
            if (parts.Length != 2 || parts[1] != binding ||
                !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out after) || after <= 0)
                throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
        }
        var page = await source.EventsAsync(actor, after, limit + 1, ct) ?? throw Unavailable();
        if (page.Count > limit + 1) throw Unavailable();
        var last = after;
        var ids = new HashSet<Guid>();
        foreach (var row in page)
        {
            if (row.Sequence <= last || row.EventId == Guid.Empty || !ids.Add(row.EventId) ||
                row.ResourceId == Guid.Empty || row.Version < 1 || string.IsNullOrWhiteSpace(row.Type) ||
                row.OccurredAt > clock.GetUtcNow()) throw Unavailable();
            last = row.Sequence;
        }
        await Current(actor, op, null, ct);
        var items = page.Take(limit).ToArray();
        return new(items, page.Count > limit ? items[^1].Sequence.ToString(CultureInfo.InvariantCulture) + "." + binding : null);
    }

    private static string Demand(decimal trips, int available, ForecastPolicy p)
    {
        if (available == 0) return trips == 0 ? "low" : "high";
        var ratio = trips * 10000m / ((decimal)available * p.TripsPerCaptainPerSlot);
        return ratio < p.LowBasisPoints ? "low" : ratio >= p.HighBasisPoints ? "high" : "balanced";
    }
    private static (int Completion, int Cancellation) Rates(int total, int completed, int cancelled)
    {
        if (total < 0 || completed < 0 || cancelled < 0 || (long)completed + cancelled > total) throw Unavailable();
        return total == 0 ? (0,0) : (Round(10000m * completed / total), Round(10000m * cancelled / total));
    }
    // A change from nothing has no percentage: it is left out, never invented,
    // so the first day of service still has a dashboard.
    private static int? Change(long current, long prior) =>
        prior == 0 ? current == 0 ? 0 : null : Round(((decimal)current - prior) * 10000m / prior);
    private static int Round(decimal value)
    {
        var rounded = decimal.Round(value, 0, MidpointRounding.AwayFromZero);
        if (rounded < int.MinValue || rounded > int.MaxValue) throw Unavailable();
        return (int)rounded;
    }
    private static void ValidateMoney(Money money)
    {
        if (money.MinorUnits < 0 || money.Currency.Length != 3 || money.Currency.Any(c => c is < 'A' or > 'Z')) throw Unavailable();
    }
    private static void ValidateDaily(IReadOnlyList<DailyEarnings> daily, string? currency)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var d in daily)
        {
            ValidateMoney(d.Amount);
            currency ??= d.Amount.Currency;
            if (d.Amount.Currency != currency || d.Trips < 0 || d.OnlineMinutes < 0 ||
                string.IsNullOrWhiteSpace(d.Day) || !seen.Add(d.Day)) throw Unavailable();
        }
    }
    private static void ValidateMetrics(IReadOnlyList<Metric> metrics)
    {
        if (metrics.Any(m => string.IsNullOrWhiteSpace(m.Key) || string.IsNullOrWhiteSpace(m.Unit) ||
            !double.IsFinite(m.Value))) throw Unavailable();
    }
    private static void Require(AuthenticatedActor actor, string op)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("adm-01." + op, StringComparer.Ordinal)) throw AppFault.Forbidden();
    }
    private async Task Current(AuthenticatedActor actor, string op, Guid? cityId, CancellationToken ct)
    {
        if (!await source.IsCurrentAsync(actor, op, cityId, ct)) throw AppFault.Forbidden();
    }
    private static AppFault Unavailable() => new(503,"report_source_unavailable","مصدر التقرير غير جاهز");
}
