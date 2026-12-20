using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Reporting;

public sealed record LiveReportPolicy(TimeZoneInfo Zone, TimeSpan Presence);

/// <summary>Dashboard and report figures from the stored trips, collections, duty,
/// offers, ratings and tickets of the staff member's city. Each report is read in one
/// repeatable-read snapshot, so its figures agree with each other; the session and
/// city are checked again before it is returned. Revenue is collected money only:
/// cash the captain confirmed, or an electronic payment that succeeded.</summary>
public sealed partial class LiveReportSource(NuqlaDbContext db, TimeProvider clock, LiveReportPolicy policy,
    CaptainRegistrationPolicy places, IReportSessionAuthority sessions)
    : IDashboardReportSource, ITripReportSource, IOperationalReportSource, IReportDataScope
{
    private const string Currency = "YER";
    private static readonly TimeSpan Longest = TimeSpan.FromDays(92);
    private long _snapshot;

    // A staff member without an assignment reaches nothing; without a city, every city.
    private async Task<(bool Found, Guid? City)> StaffAsync(Guid actor, CancellationToken ct)
    {
        var row = await db.Set<StaffAssignment>().AsNoTracking().Where(a => a.ActorId == actor)
            .Select(a => new { a.CityId }).SingleOrDefaultAsync(ct);
        return (row is not null, row?.CityId);
    }

    public async Task<bool> AllowsAsync(AuthenticatedActor current, string operation, ReportSelection selection, CancellationToken ct)
    {
        if (operation == "createExport") Exportable(selection);
        var staff = await StaffAsync(current.Id, ct);
        if (!staff.Found || staff.City is { } own && selection.CityId is { } asked && asked != own) return false;
        return selection.CityId is not { } city || places.Cities.Any(c => c.Id == city);
    }

    public async Task<bool> IsCurrentAsync(AuthenticatedActor actor, string operation, Guid? cityId, CancellationToken ct)
    {
        var current = await sessions.ReadCurrentAsync(actor.Id, actor.SessionId, ct);
        if (current is null || !current.Permissions.Contains("adm-01." + operation, StringComparer.Ordinal)) return false;
        var staff = await StaffAsync(actor.Id, ct);
        return staff.Found && (cityId is null || (staff.City is null || staff.City == cityId) && places.Cities.Any(c => c.Id == cityId));
    }

    public Task<bool> IsSnapshotCurrentAsync(AuthenticatedActor actor, ReportCompositeFence fence, CancellationToken ct) =>
        fence.Sources.All(s => s.Revision == _snapshot) ? IsCurrentAsync(actor, fence.Operation, fence.CityId, ct) : Task.FromResult(false);
    public Task<bool> IsTripSnapshotCurrentAsync(AuthenticatedActor actor, OperationalReportFence fence, CancellationToken ct) =>
        IsOperationalSnapshotCurrentAsync(actor, fence, ct);
    public Task<bool> IsOperationalSnapshotCurrentAsync(AuthenticatedActor actor, OperationalReportFence fence, CancellationToken ct) =>
        fence.Sources.All(s => s.Revision == Revision) ? IsCurrentAsync(actor, fence.Operation, fence.Selection.CityId, ct) : Task.FromResult(false);

    private string Revision => _snapshot.ToString(CultureInfo.InvariantCulture);

    private async Task<T> ReadAsync<T>(Func<Task<T>> read, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        _snapshot = await db.Database.SqlQuery<long>(
            $"""SELECT pg_snapshot_xmax(pg_current_snapshot())::text::bigint AS "Value" """).SingleAsync(ct);
        return await read();
    }

    private OperationalReportFence Fence(AuthenticatedActor actor, string operation, ReportSelection selection, params string[] sources) =>
        new(operation, actor.Id, actor.SessionId, selection, sources.Select(s => new OperationalSourceEvidence(s, Revision)).ToArray());

    private async Task<Guid?> CityAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct)
    {
        Bounded(selection.From, selection.To);
        return (await StaffAsync(actor.Id, ct)).City ?? selection.CityId;
    }
    private static void Bounded(DateTimeOffset from, DateTimeOffset to)
    {
        if (to - from > Longest) throw AppFault.Invalid("أقصى فترة للتقرير 92 يومًا");
    }
    private static void CityOnly(ReportSelection s)
    {
        if (s.CategoryId is not null || s.PaymentMethodId is not null || s.ZoneId is not null || s.Status is not null)
            throw AppFault.Invalid("هذا التقرير يُصفّى حسب المدينة والفترة فقط");
    }

    private IQueryable<TripLifecycle> Trips(Guid? city) => db.Set<TripLifecycle>().AsNoTracking()
        .Where(t => city == null || db.Set<ServiceZoneRow>().Any(z => z.Id == t.ZoneId && z.CityId == city));
    private static TripLifecycleStatus? ParseStatus(string? value) => value is null ? null
        : Enum.TryParse<TripLifecycleStatus>(value, true, out var parsed) && Name(parsed) == value ? parsed
        : throw AppFault.Invalid("حالة الرحلة غير معروفة");
    private IQueryable<TripLifecycle> Trips(Guid? city, ReportSelection s)
    {
        var status = ParseStatus(s.Status);
        return Trips(city).Where(t => (s.ZoneId == null || t.ZoneId == s.ZoneId) && (s.CategoryId == null || t.CategoryId == s.CategoryId) &&
            (s.PaymentMethodId == null || t.PaymentMethodId == s.PaymentMethodId) && (status == null || t.Status == status));
    }
    private IQueryable<Guid> Captains(Guid? city) => db.Set<UserAccount>().AsNoTracking().Where(a => a.Role == "captain" &&
        (city == null || db.Set<CaptainRegistrationRecord>().Any(r => r.CaptainId == a.Id && r.CityId == city))).Select(a => a.Id);
    private static string Name(TripLifecycleStatus status) => JsonName(status.ToString());
    private static string JsonName(string value) => char.ToLowerInvariant(value[0]) + value[1..];

    private sealed record Collected(long Gross, long Commission, long Cash);
    private sealed record Collection(DateTimeOffset At, long Gross, long Commission, bool Cash);
    // Collected money: a coupon discount was never paid by the rider and is taken from the
    // company's commission, so the captain's share is the same with and without it.
    private async Task<List<Collection>> CollectionsAsync(IQueryable<TripLifecycle> trips, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var rows = await trips.Where(t => t.CashConfirmedAt >= from && t.CashConfirmedAt < to)
            .Select(t => new Collection(t.CashConfirmedAt!.Value, t.FinalFareMinor!.Value - Math.Min(t.DiscountMinor, t.FinalFareMinor!.Value),
                t.FinalCommissionMinor!.Value - Math.Min(t.DiscountMinor, t.FinalFareMinor!.Value), true)).ToListAsync(ct);
        // An electronic fare is collected when its earning is recorded, at its capture. The earning holds the whole
        // fare; the rider paid it less the coupon, which the company bears exactly as for cash.
        rows.AddRange(await db.Set<CaptainEarning>().AsNoTracking().Where(e => e.RecordedAt >= from && e.RecordedAt < to)
            .Join(trips, e => e.TripId, t => t.Id, (e, t) => new Collection(e.RecordedAt, e.GrossMinor - Math.Min(t.DiscountMinor, e.GrossMinor),
                e.CommissionMinor - Math.Min(t.DiscountMinor, e.GrossMinor), false)).ToListAsync(ct));
        return rows;
    }
    private static Collected Total(IEnumerable<Collection> rows) =>
        rows.Aggregate(new Collected(0, 0, 0), (sum, r) => checked(new(sum.Gross + r.Gross, sum.Commission + r.Commission, sum.Cash + (r.Cash ? r.Gross : 0))));
    private async Task<long> RefundsAsync(IQueryable<TripLifecycle> trips, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        await db.Set<PaymentOperation>().AsNoTracking().Where(p => p.Kind == PaymentKind.Refund && p.Status == PaymentStatus.Succeeded &&
            p.UpdatedAt >= from && p.UpdatedAt < to && trips.Any(t => t.Id == p.TripId)).SumAsync(p => p.AmountMinor, ct);

    private sealed class DutyRow { public Guid CaptainId { get; set; } public decimal Seconds { get; set; } }
    /// <summary>Observed online or busy seconds. A heartbeat counts for at most the presence
    /// limit, so an earlier observation than that cannot contribute and is not read.</summary>
    private async Task<Dictionary<Guid, decimal>> OnlineAsync(Guid? city, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var ids = await Captains(city).ToArrayAsync(ct);
        var earliest = from - policy.Presence;
        var rows = await db.Database.SqlQuery<DutyRow>($"""
            SELECT "CaptainId", COALESCE(SUM(GREATEST(0, EXTRACT(EPOCH FROM (
                LEAST(next_at, {to}, "LastHeartbeat" + {policy.Presence}) - GREATEST("ObservedAt", {from}, "LastHeartbeat"))))), 0)::numeric AS "Seconds"
            FROM (SELECT *, LEAD("ObservedAt", 1, {to}) OVER (PARTITION BY "CaptainId" ORDER BY "ObservedAt", "Version") AS next_at
                FROM fleet.duty_observations WHERE "CaptainId" = ANY({ids}) AND "ObservedAt" >= {earliest} AND "ObservedAt" <= {to}) AS observed
            WHERE "State" IN ('Online', 'Busy') AND "LastHeartbeat" IS NOT NULL
            GROUP BY "CaptainId"
            """).ToListAsync(ct);
        return rows.Where(r => r.Seconds > 0).ToDictionary(r => r.CaptainId, r => r.Seconds);
    }

    private DateTime LocalDay(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, policy.Zone).Date;
    private DateTimeOffset Start(DateTime day) => new DateTimeOffset(day, policy.Zone.GetUtcOffset(day)).ToUniversalTime();

    /// <summary>The last seven local days, today so far included.</summary>
    private async Task<List<DailyEarnings>> DailyAsync(Guid city, List<DateTimeOffset> booked, List<Collection> money, DateTimeOffset now, CancellationToken ct)
    {
        var today = LocalDay(now);
        var daily = new List<DailyEarnings>();
        for (var day = today.AddDays(-6); day <= today; day = day.AddDays(1))
        {
            DateTimeOffset from = Start(day), to = day == today ? now : Start(day.AddDays(1));
            var online = from < to ? (await OnlineAsync(city, from, to, ct)).Values.Sum() : 0;
            daily.Add(new(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                new(Total(money.Where(m => LocalDay(m.At) == day)).Gross, Currency),
                booked.Count(at => LocalDay(at) == day), (int)(online / 60)));
        }
        return daily;
    }

    public async Task<DashboardFacts?> DashboardAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        var staff = await StaffAsync(actor.Id, ct);
        // Staff of every city see the first open one: the original screen names one city.
        var city = places.Cities.FirstOrDefault(c => staff.City is { } own ? c.Id == own : c.Enabled);
        if (!staff.Found || city is null) return null;
        return await ReadAsync<DashboardFacts?>(async () =>
        {
            var now = clock.GetUtcNow();
            var today = LocalDay(now);
            var start = Start(today);
            var first = Start(today.AddDays(-6));
            // Today so far is compared with the same part of yesterday.
            var priorStart = Start(today.AddDays(-1));
            var priorEnd = priorStart + (now - start);
            var trips = Trips(city.Id);
            var booked = await trips.Where(t => t.BookedAt >= first && t.BookedAt <= now).Select(t => t.BookedAt).ToListAsync(ct);
            var money = await CollectionsAsync(trips, first, now, ct);
            var daily = await DailyAsync(city.Id, booked, money, now, ct);
            var captains = Captains(city.Id);
            var fresh = now - policy.Presence;
            var available = await db.Set<FleetDutyRecord>().AsNoTracking().CountAsync(d => d.State == DutyState.Online &&
                d.LastHeartbeat > fresh && captains.Contains(d.CaptainId), ct);
            var pending = await trips.CountAsync(t => t.Status == TripLifecycleStatus.Searching, ct);
            var alerts = await db.Set<SupportTicket>().AsNoTracking().CountAsync(t => t.Category == SupportTicket.SafetyCategory &&
                t.Status != TicketStatus.Closed && (t.TripId != null ? trips.Any(x => x.Id == t.TripId) :
                    t.RequesterRole == TicketRequesterRole.Rider || captains.Contains(t.RequesterId)), ct);
            var reviews = await db.Set<DocumentReview>().AsNoTracking().Where(d => d.State == DocumentReviewState.Pending &&
                captains.Contains(d.CaptainId)).Select(d => d.CaptainId).Distinct().CountAsync(ct);
            return new(city.Id, city.Name, now, booked.Count(at => at >= start), booked.Count(at => at >= priorStart && at < priorEnd),
                new(Total(money.Where(m => m.At >= start)).Gross, Currency),
                new(Total(money.Where(m => m.At >= priorStart && m.At < priorEnd)).Gross, Currency),
                available, pending, alerts, reviews, daily, new("getDashboard", actor.Id, actor.SessionId, city.Id, null,
                    new[] { "alerts", "captainReviews", "finance", "fleet", "trips" }.Select(s => new ReportSourceRevision(s, _snapshot)).ToArray()));
        }, ct);
    }

    public async Task<AnalyticsFacts?> AnalyticsAsync(AuthenticatedActor actor, Guid? cityId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        var staff = await StaffAsync(actor.Id, ct);
        var wanted = cityId ?? staff.City;
        var city = places.Cities.FirstOrDefault(c => wanted is { } id ? c.Id == id : c.Enabled);
        if (!staff.Found || city is null) return null;
        var end = (to ?? clock.GetUtcNow()).ToUniversalTime();
        var begin = (from ?? Start(LocalDay(end).AddDays(-6))).ToUniversalTime();
        Bounded(begin, end);
        return await ReadAsync<AnalyticsFacts?>(async () =>
        {
            var prior = begin - (end - begin);
            var rows = await Trips(city.Id).Where(t => t.BookedAt >= prior && t.BookedAt < end)
                .Select(t => new { t.BookedAt, t.Status, t.ArrivedAt }).ToListAsync(ct);
            var now = rows.Where(r => r.BookedAt >= begin).ToArray();
            var before = rows.Where(r => r.BookedAt < begin).ToArray();
            static int Wait(IEnumerable<TimeSpan> waits) => (int)Math.Round(waits.Select(w => w.TotalSeconds).DefaultIfEmpty(0).Average());
            var ratings = db.Set<TripParticipantRating>().AsNoTracking().Where(r => r.ActorRole == "rider" &&
                r.CreatedAt >= begin && r.CreatedAt < end && Trips(city.Id).Any(t => t.Id == r.TripId));
            // Scores start at one, so zero can only mean that nobody has rated yet.
            var rating = await ratings.AverageAsync(r => (double?)r.Score, ct) ?? 0;
            var counts = now.ToLookup(r => LocalDay(r.BookedAt));
            var last = LocalDay(end.AddTicks(-1));
            var daily = new List<Metric>();
            for (var day = LocalDay(begin); day <= last; day = day.AddDays(1))
                daily.Add(new(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), counts[day].Count(), "trips"));
            DateTimeOffset? peakFrom = null, peakTo = null;
            if (now.Length > 0)
            {
                // Busiest three consecutive hours of the period, shown on its last day.
                var hours = now.ToLookup(r => TimeZoneInfo.ConvertTime(r.BookedAt, policy.Zone).Hour);
                var hour = Enumerable.Range(0, 22).MaxBy(h => hours[h].Count() + hours[h + 1].Count() + hours[h + 2].Count());
                peakFrom = Start(LocalDay(now.Max(r => r.BookedAt))).AddHours(hour);
                peakTo = peakFrom.Value.AddHours(3);
            }
            return new(city.Id, now.Length, now.Count(r => r.Status == TripLifecycleStatus.Completed), now.Count(r => r.Status == TripLifecycleStatus.Cancelled),
                before.Length, before.Count(r => r.Status == TripLifecycleStatus.Completed), before.Count(r => r.Status == TripLifecycleStatus.Cancelled),
                Wait(now.Where(r => r.ArrivedAt != null).Select(r => r.ArrivedAt!.Value - r.BookedAt)),
                Wait(before.Where(r => r.ArrivedAt != null).Select(r => r.ArrivedAt!.Value - r.BookedAt)), rating, daily, peakFrom, peakTo);
        }, ct);
    }

    public async Task<TripReportData?> ReadAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct)
    {
        var city = await CityAsync(actor, selection, ct);
        return await ReadAsync<TripReportData?>(async () =>
        {
            var zones = await db.Set<ServiceZoneRow>().AsNoTracking().Select(z => new { z.Id, z.CityId }).ToDictionaryAsync(z => z.Id, z => z.CityId, ct);
            var names = places.Cities.ToDictionary(c => c.Id, c => c.Name);
            var rows = await Trips(city, selection).Where(t => t.BookedAt >= selection.From && t.BookedAt < selection.To)
                .Select(t => new { t.Id, t.BookedAt, t.Status, t.ZoneId, t.CategoryId, t.PaymentMethodId, t.AssignedAt, t.ArrivedAt, t.FinalFareMinor }).ToListAsync(ct);
            return new(rows.Select(t =>
            {
                Guid? place = zones.TryGetValue(t.ZoneId, out var id) ? id : null;
                return new TripReportFact(t.Id, t.BookedAt, Name(t.Status), t.ZoneId, place, place is { } p ? names.GetValueOrDefault(p) : null,
                    t.CategoryId, t.PaymentMethodId, t.ArrivedAt is { } arrived && t.AssignedAt is { } assigned ? (int)(arrived - assigned).TotalSeconds : null,
                    t.FinalFareMinor, t.FinalFareMinor is null ? null : Currency);
            }).ToArray(), Currency, Fence(actor, "getTripReport", selection, "finance", "trips"));
        }, ct);
    }

    public async Task<OperationalReportSnapshot<RevenueFacts>?> RevenueAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct)
    {
        var city = await CityAsync(actor, selection, ct);
        return await ReadAsync<OperationalReportSnapshot<RevenueFacts>?>(async () =>
        {
            var trips = Trips(city, selection);
            var sum = Total(await CollectionsAsync(trips, selection.From, selection.To, ct));
            return new(new(Currency, sum.Gross, sum.Commission, sum.Gross - sum.Commission,
                await RefundsAsync(trips, selection.From, selection.To, ct), sum.Cash, sum.Gross - sum.Cash),
                Fence(actor, "getRevenueReport", selection, "finance"));
        }, ct);
    }

    public async Task<OperationalReportSnapshot<PaymentFacts>?> PaymentsAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct)
    {
        var city = await CityAsync(actor, selection, ct);
        return await ReadAsync<OperationalReportSnapshot<PaymentFacts>?>(async () =>
        {
            var trips = Trips(city, selection);
            var cash = trips.Where(t => t.PaymentMethodId == InitialCashPolicy.MethodId && t.Status == TripLifecycleStatus.Completed &&
                t.CompletedAt >= selection.From && t.CompletedAt < selection.To);
            var total = await cash.CountAsync(ct);
            var confirmed = await cash.CountAsync(t => t.CashConfirmedAt != null, ct);
            var electronic = await db.Set<PaymentOperation>().AsNoTracking().Where(p => p.Kind == PaymentKind.Fare && p.CreatedAt >= selection.From &&
                p.CreatedAt < selection.To && trips.Any(t => t.Id == p.TripId)).GroupBy(p => p.Status)
                .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
            // The same trip recorded as collected twice: in cash and electronically.
            var twice = await cash.CountAsync(t => t.CashConfirmedAt != null && (db.Set<CaptainEarning>().Any(e => e.TripId == t.Id) ||
                db.Set<PaymentOperation>().Any(p => p.TripId == t.Id && p.Kind == PaymentKind.Fare && p.Status != PaymentStatus.Failed)), ct);
            return new(new(Currency, total + electronic.Values.Sum(), confirmed + electronic.GetValueOrDefault(PaymentStatus.Succeeded),
                total - confirmed + electronic.GetValueOrDefault(PaymentStatus.Pending), electronic.GetValueOrDefault(PaymentStatus.Failed),
                await RefundsAsync(trips, selection.From, selection.To, ct), twice), Fence(actor, "getPaymentReport", selection, "finance"));
        }, ct);
    }

    public async Task<OperationalReportSnapshot<CaptainFacts>?> CaptainsAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct)
    {
        var city = await CityAsync(actor, selection, ct);
        CityOnly(selection);
        return await ReadAsync<OperationalReportSnapshot<CaptainFacts>?>(async () =>
        {
            DateTimeOffset from = selection.From, to = selection.To < clock.GetUtcNow() ? selection.To : clock.GetUtcNow();
            var captains = Captains(city);
            var online = from < to ? await OnlineAsync(city, from, to, ct) : [];
            var assigned = (await db.Set<TripLifecycle>().AsNoTracking().Where(t => t.AssignedAt >= from && t.AssignedAt < to &&
                t.CaptainId != null && captains.Contains(t.CaptainId.Value))
                .Select(t => new { Captain = t.CaptainId!.Value, ByCaptain = t.Status == TripLifecycleStatus.Cancelled &&
                    db.Set<TripCancellationQuote>().Any(q => q.Id == t.CancellationQuoteId && q.ActorRole == "captain") }).ToListAsync(ct)).ToLookup(t => t.Captain);
            var offers = (await db.Set<DispatchOffer>().AsNoTracking().Where(o => o.IssuedAt >= from && o.IssuedAt < to && captains.Contains(o.CaptainId) &&
                (o.State == DispatchOfferState.Accepted || o.State == DispatchOfferState.Rejected || o.State == DispatchOfferState.Expired))
                .Select(o => new { o.CaptainId, Accepted = o.State == DispatchOfferState.Accepted }).ToListAsync(ct)).ToLookup(o => o.CaptainId);
            var active = online.Keys.Concat(assigned.Select(g => g.Key)).ToHashSet();
            var ratings = (await db.Set<TripParticipantRating>().AsNoTracking().Where(r => r.ActorRole == "rider" && r.CreatedAt >= from && r.CreatedAt < to &&
                captains.Contains(r.RecipientId)).GroupBy(r => r.RecipientId).Select(g => new { g.Key, Mean = g.Average(r => (decimal)r.Score) })
                .ToListAsync(ct)).Where(r => active.Contains(r.Key)).ToArray();
            var offered = offers.Where(g => active.Contains(g.Key)).ToArray();
            return new(new(active.Count, offered.Sum(g => 10000L * g.Count(o => o.Accepted) / g.Count()), offered.Length,
                assigned.Sum(g => 10000L * g.Count(t => t.ByCaptain) / g.Count()), assigned.Count,
                ratings.Sum(r => r.Mean), ratings.Length, (long)online.Values.Sum(), online.Count),
                Fence(actor, "getCaptainReport", selection, "dispatch", "duty", "ratings"));
        }, ct);
    }

    public async Task<OperationalReportSnapshot<RiderFacts>?> RidersAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct)
    {
        var city = await CityAsync(actor, selection, ct);
        CityOnly(selection);
        return await ReadAsync<OperationalReportSnapshot<RiderFacts>?>(async () =>
        {
            DateTimeOffset from = selection.From, to = selection.To, prior = from - (to - from);
            var trips = Trips(city);
            var current = trips.Where(t => t.BookedAt >= from && t.BookedAt < to);
            var riders = await current.Select(t => t.RiderId).Distinct().ToListAsync(ct);
            // New means the first booking ever in this city, not merely a new account.
            var known = trips.Where(t => t.BookedAt < from);
            var fresh = await current.Where(t => !known.Any(k => k.RiderId == t.RiderId)).Select(t => t.RiderId).Distinct().CountAsync(ct);
            var earlier = await trips.Where(t => t.BookedAt >= prior && t.BookedAt < from).Select(t => t.RiderId).Distinct().ToListAsync(ct);
            var completed = await current.CountAsync(t => t.Status == TripLifecycleStatus.Completed, ct);
            var complaints = await db.Set<SupportTicket>().AsNoTracking().CountAsync(t => t.RequesterRole == TicketRequesterRole.Rider &&
                t.CreatedAt >= from && t.CreatedAt < to && (t.TripId == null || trips.Any(x => x.Id == t.TripId)), ct);
            return new(new(riders.Count, fresh, earlier.Count, earlier.Intersect(riders).Count(), completed, complaints),
                Fence(actor, "getRiderReport", selection, "identity", "support", "trips"));
        }, ct);
    }

    private const int ComparedWeeks = 4, HoursAhead = 12;
    /// <summary>The busiest of the next twelve full hours in each zone, judged by the bookings of
    /// the same hour and weekday in the last four weeks. A week without any service counts as zero.</summary>
    public async Task<ForecastFacts?> ForecastAsync(AuthenticatedActor actor, Guid? cityId, CancellationToken ct)
    {
        var staff = await StaffAsync(actor.Id, ct);
        var wanted = cityId ?? staff.City;
        var city = places.Cities.FirstOrDefault(c => wanted is { } id ? c.Id == id : c.Enabled);
        if (!staff.Found || city is null) return null;
        return await ReadAsync<ForecastFacts?>(async () =>
        {
            var now = clock.GetUtcNow();
            var zones = (await db.Set<ServiceZoneRow>().AsNoTracking().Where(z => z.Enabled && z.CityId == city.Id).OrderBy(z => z.Id).ToListAsync(ct))
                .Select(z => z.ToDomain()).ToArray();
            if (zones.Length == 0) return null;
            var firstHour = new DateTimeOffset(now.UtcTicks - now.UtcTicks % TimeSpan.TicksPerHour, TimeSpan.Zero).AddHours(1);
            var weekStart = Start(LocalDay(now).AddDays(-6));
            var earliest = firstHour.AddDays(-7 * ComparedWeeks);
            var trips = Trips(city.Id);
            var booked = await trips.Where(t => t.BookedAt >= earliest && t.BookedAt <= now).Select(t => new { t.ZoneId, t.BookedAt }).ToListAsync(ct);
            // Bookings of one zone, by hours ahead and by weeks back.
            var past = booked.Select(b => (b.ZoneId, Hours: (int)Math.Floor((b.BookedAt - earliest).TotalHours)))
                .Where(b => b.Hours % 168 < HoursAhead && b.Hours / 168 < ComparedWeeks)
                .CountBy(b => (b.ZoneId, Hour: b.Hours % 168, Week: b.Hours / 168)).ToDictionary();
            var available = (await LiveFleetDemand.AvailableAsync(db, zones, Captains(city.Id), now - policy.Presence, now, ct)).CountBy(x => x.ZoneId).ToDictionary();
            var pending = (await trips.Where(t => t.Status == TripLifecycleStatus.Searching).GroupBy(t => t.ZoneId)
                .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct)).ToDictionary(x => x.Key, x => x.Count);
            var facts = zones.Select(z =>
            {
                int[] At(int hour) => Enumerable.Range(0, ComparedWeeks).Select(week => past.GetValueOrDefault((z.Id, hour, week))).ToArray();
                var peak = Enumerable.Range(0, HoursAhead).MaxBy(hour => At(hour).Sum());
                return new ForecastZoneFacts(z.Id, z.Name, available.GetValueOrDefault(z.Id), pending.GetValueOrDefault(z.Id), firstHour.AddHours(peak), At(peak));
            }).ToArray();
            var daily = await DailyAsync(city.Id, booked.Where(b => b.BookedAt >= weekStart).Select(b => b.BookedAt).ToList(),
                await CollectionsAsync(trips, weekStart, now, ct), now, ct);
            return new(city.Id, now, facts, daily, facts.Min(z => z.PeakAt), facts.Max(z => z.PeakAt).AddHours(1),
                new("getDemandForecast", actor.Id, actor.SessionId, city.Id, null, [new("fleet", _snapshot), new("history", _snapshot)]));
        }, ct);
    }

    // Not offered by this host; the operations are not mapped.
    public Task<ReportSummary?> SummaryAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct) => Task.FromResult<ReportSummary?>(null);
    public Task<IReadOnlyList<LiveEvent>?> EventsAsync(AuthenticatedActor actor, long after, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LiveEvent>?>(null);
}
