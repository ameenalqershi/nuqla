using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;

namespace Nuqla.Infrastructure.Reporting;

/// <summary>The rows behind each report, for its exported file. They follow the same
/// rules as the figures on the screen, so a column adds up to the figure shown.
/// Riders appear by reference only: the file leaves the system, so it carries no
/// rider name or phone.</summary>
public sealed partial class LiveReportSource : IReportRows
{
    private const string Rial = "ر.ي", Count = "عدد", Percent = "%";
    private (Guid Actor, Guid? City, ReportSelection Selection, IReadOnlyList<ReportRow> Rows)? _rows;

    /// <summary>Refuses what cannot be exported before a job is stored.</summary>
    private static void Exportable(ReportSelection s)
    {
        Bounded(s.From, s.To);
        if (s.Kind == "audit") throw AppFault.Invalid("سجل العمليات لا يُصدَّر من التقارير");
        if (s.Kind is "captains" or "riders") CityOnly(s);
        else ParseStatus(s.Status);
    }

    public async Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor, string operation, ReportSelection selection,
        Guid? after, int take, CancellationToken ct)
    {
        // The rows leave the system, so every page asks for the live session and city itself.
        var city = await CityAsync(actor, operation is "queryReport" or "createExport" ? operation : throw AppFault.Forbidden(), selection, ct);
        // One export reads many pages in one scope; they must come from one reading.
        if (_rows is not { } cached || cached.Actor != actor.Id || cached.City != city || cached.Selection != selection)
        {
            Exportable(selection);
            var rows = selection.Kind switch
            {
                "trips" => await TripRowsAsync(city, selection, ct),
                "revenue" => await RevenueRowsAsync(city, selection, ct),
                "payments" => await PaymentRowsAsync(city, selection, ct),
                "captains" => await CaptainRowsAsync(city, selection, ct),
                _ => await RiderRowsAsync(city, selection, ct),
            };
            cached = (actor.Id, city, selection, rows.OrderBy(r => r.Id).ToArray());
            _rows = cached;
            // A move to another city while the rows were read must not hand over the old city once more.
            if (await CityAsync(actor, operation, selection, ct) != city) throw AppFault.Forbidden();
        }
        return cached.Rows.Where(r => after is not { } last || r.Id.CompareTo(last) > 0).Take(take).ToArray();
    }

    private static Metric Money(string name, long minor) => new(name, (double)(minor / 100m), Rial);
    private static Metric Share(string name, int part, int whole) => new(name, Math.Round(100.0 * part / whole, 1), Percent);
    private string At(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, policy.Zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    private static string Arabic(TripLifecycleStatus status) => status switch
    {
        TripLifecycleStatus.Searching => "بحث عن كابتن",
        TripLifecycleStatus.Assigned or TripLifecycleStatus.Arriving => "الكابتن في الطريق",
        TripLifecycleStatus.Arrived => "وصل الكابتن",
        TripLifecycleStatus.InProgress => "جارية",
        TripLifecycleStatus.Completed => "مكتملة",
        TripLifecycleStatus.Cancelled => "ملغاة",
        TripLifecycleStatus.NoShow => "عدم حضور",
        _ => throw new InvalidOperationException("Unknown trip status."),
    };

    private async Task<List<ReportRow>> TripRowsAsync(Guid? city, ReportSelection s, CancellationToken ct)
    {
        var zones = await db.Set<Geography.ServiceZoneRow>().AsNoTracking().Select(z => new { z.Id, z.CityId }).ToDictionaryAsync(z => z.Id, z => z.CityId, ct);
        var names = places.Cities.ToDictionary(c => c.Id, c => c.Name);
        var trips = await Trips(city, s).Where(t => t.BookedAt >= s.From && t.BookedAt < s.To).OrderBy(t => t.Id).Take(Limit)
            .Select(t => new { t.Id, t.BookedAt, t.Status, t.ZoneId, t.AssignedAt, t.ArrivedAt, t.FinalFareMinor }).ToListAsync(ct);
        return [.. trips.Select(t =>
        {
            var metrics = new List<Metric>();
            if (t.FinalFareMinor is { } fare) metrics.Add(Money("الأجرة", fare));
            if (t.ArrivedAt is { } arrived && t.AssignedAt is { } assigned)
                metrics.Add(new("وقت الوصول", Math.Round((arrived - assigned).TotalMinutes, 1), "دقيقة"));
            var place = zones.TryGetValue(t.ZoneId, out var id) ? names.GetValueOrDefault(id) : null;
            return new ReportRow(t.Id, string.Join(" • ", new[] { At(t.BookedAt), place, Arabic(t.Status) }.OfType<string>()), metrics);
        })];
    }

    private async Task<List<ReportRow>> RevenueRowsAsync(Guid? city, ReportSelection s, CancellationToken ct)
    {
        var trips = Trips(city, s);
        var rows = await trips.Where(t => t.CashConfirmedAt >= s.From && t.CashConfirmedAt < s.To).OrderBy(t => t.Id).Take(Limit)
            .Select(t => new { t.Id, At = t.CashConfirmedAt!.Value, Gross = t.FinalFareMinor!.Value - Math.Min(t.DiscountMinor, t.FinalFareMinor!.Value),
                Commission = t.FinalCommissionMinor!.Value - Math.Min(t.DiscountMinor, t.FinalFareMinor!.Value), Cash = true }).ToListAsync(ct);
        rows.AddRange(await db.Set<CaptainEarning>().AsNoTracking().Where(e => e.RecordedAt >= s.From && e.RecordedAt < s.To)
            .Join(trips, e => e.TripId, t => t.Id, (e, t) => new { Id = e.TripId, At = e.RecordedAt, Gross = e.GrossMinor - Math.Min(t.DiscountMinor, e.GrossMinor),
                Commission = e.CommissionMinor - Math.Min(t.DiscountMinor, e.GrossMinor), Cash = false })
            .OrderBy(e => e.Id).Take(Limit).ToListAsync(ct));
        var refunds = await db.Set<PaymentOperation>().AsNoTracking().Where(p => p.Kind == PaymentKind.Refund && p.Status == PaymentStatus.Succeeded &&
            p.UpdatedAt >= s.From && p.UpdatedAt < s.To && trips.Any(t => t.Id == p.TripId)).OrderBy(p => p.Id).Take(Limit)
            .Select(p => new { Id = p.TripId, At = p.UpdatedAt, p.AmountMinor }).ToListAsync(ct);
        var collected = rows.ToLookup(r => r.Id);
        var returned = refunds.ToLookup(r => r.Id);
        return [.. collected.Select(g => g.Key).Union(returned.Select(g => g.Key)).Select(id =>
        {
            long gross = collected[id].Sum(r => r.Gross), commission = collected[id].Sum(r => r.Commission), cash = collected[id].Where(r => r.Cash).Sum(r => r.Gross);
            var at = collected[id].Select(r => r.At).Concat(returned[id].Select(r => r.At)).Min();
            return new ReportRow(id, At(at), [Money("المحصّل", gross), Money("عمولة المنصة", commission), Money("مستحق الكابتن", gross - commission),
                Money("نقدًا", cash), Money("إلكترونيًا", gross - cash), Money("المسترد", returned[id].Sum(r => r.AmountMinor))]);
        })];
    }

    private async Task<List<ReportRow>> PaymentRowsAsync(Guid? city, ReportSelection s, CancellationToken ct)
    {
        var trips = Trips(city, s);
        var cash = await trips.Where(t => t.PaymentMethodId == InitialCashPolicy.MethodId && t.Status == TripLifecycleStatus.Completed &&
            t.CompletedAt >= s.From && t.CompletedAt < s.To).OrderBy(t => t.Id).Take(Limit)
            .Select(t => new { t.Id, At = t.CompletedAt!.Value, FinalFareMinor = t.FinalFareMinor - Math.Min(t.DiscountMinor, t.FinalFareMinor ?? 0), Confirmed = t.CashConfirmedAt != null }).ToListAsync(ct);
        var other = await db.Set<PaymentOperation>().AsNoTracking().Where(p => trips.Any(t => t.Id == p.TripId) &&
            (p.Kind == PaymentKind.Fare && p.CreatedAt >= s.From && p.CreatedAt < s.To ||
             p.Kind == PaymentKind.Refund && p.Status == PaymentStatus.Succeeded && p.UpdatedAt >= s.From && p.UpdatedAt < s.To))
            .OrderBy(p => p.Id).Take(Limit).Select(p => new { p.Id, p.Kind, p.Status, p.CreatedAt, p.UpdatedAt, p.AmountMinor }).ToListAsync(ct);
        var rows = cash.Select(t => new ReportRow(t.Id, $"{At(t.At)} • نقدًا • {(t.Confirmed ? "محصّلة" : "بانتظار تأكيد الكابتن")}",
            t.FinalFareMinor is { } fare ? [Money("المبلغ", fare)] : [])).ToList();
        rows.AddRange(other.Select(p => p.Kind == PaymentKind.Refund
            ? new ReportRow(p.Id, $"{At(p.UpdatedAt)} • استرداد", [Money("المسترد", p.AmountMinor)])
            : new ReportRow(p.Id, $"{At(p.CreatedAt)} • إلكترونية • {p.Status switch { PaymentStatus.Succeeded => "ناجحة", PaymentStatus.Pending => "معلقة", _ => "فاشلة" }}",
                [Money("المبلغ", p.AmountMinor)])));
        return rows;
    }

    private async Task<List<ReportRow>> CaptainRowsAsync(Guid? city, ReportSelection s, CancellationToken ct)
    {
        DateTimeOffset from = s.From, now = clock.GetUtcNow(), to = s.To < now ? s.To : now;
        if (from >= to) return [];
        var captains = Captains(city);
        var online = await OnlineAsync(city, from, to, ct);
        var assigned = (await db.Set<TripLifecycle>().AsNoTracking().Where(t => t.AssignedAt >= from && t.AssignedAt < to &&
            t.CaptainId != null && captains.Contains(t.CaptainId.Value))
            .Select(t => new { Captain = t.CaptainId!.Value, Done = t.Status == TripLifecycleStatus.Completed, ByCaptain = t.Status == TripLifecycleStatus.Cancelled &&
                db.Set<TripCancellationQuote>().Any(q => q.Id == t.CancellationQuoteId && q.ActorRole == "captain") }).ToListAsync(ct)).ToLookup(t => t.Captain);
        var offers = (await db.Set<DispatchOffer>().AsNoTracking().Where(o => o.IssuedAt >= from && o.IssuedAt < to && captains.Contains(o.CaptainId) &&
            (o.State == DispatchOfferState.Accepted || o.State == DispatchOfferState.Rejected || o.State == DispatchOfferState.Expired))
            .Select(o => new { o.CaptainId, Accepted = o.State == DispatchOfferState.Accepted }).ToListAsync(ct)).ToLookup(o => o.CaptainId);
        var ratings = await db.Set<TripParticipantRating>().AsNoTracking().Where(r => r.ActorRole == "rider" && r.CreatedAt >= from && r.CreatedAt < to &&
            captains.Contains(r.RecipientId)).GroupBy(r => r.RecipientId).Select(g => new { g.Key, Mean = g.Average(r => (double)r.Score) }).ToDictionaryAsync(r => r.Key, r => r.Mean, ct);
        var active = online.Keys.Union(assigned.Select(g => g.Key)).ToArray();
        var names = await db.Set<UserAccount>().AsNoTracking().Where(a => active.Contains(a.Id)).Select(a => new { a.Id, a.FullName }).ToDictionaryAsync(a => a.Id, a => a.FullName, ct);
        return [.. active.Select(id =>
        {
            var trips = assigned[id].ToArray();
            var answered = offers[id].ToArray();
            var metrics = new List<Metric> { new("الرحلات المسندة", trips.Length, Count), new("الرحلات المكتملة", trips.Count(t => t.Done), Count),
                new("ساعات العمل", Math.Round((double)online.GetValueOrDefault(id) / 3600, 1), "ساعة") };
            if (answered.Length > 0) metrics.Add(Share("القبول", answered.Count(o => o.Accepted), answered.Length));
            if (trips.Length > 0) metrics.Add(Share("إلغاء الكابتن", trips.Count(t => t.ByCaptain), trips.Length));
            if (ratings.TryGetValue(id, out var mean)) metrics.Add(new("التقييم", Math.Round(mean, 2), "من 5"));
            return new ReportRow(id, string.IsNullOrWhiteSpace(names.GetValueOrDefault(id)) ? "كابتن دون اسم" : names[id], metrics);
        })];
    }

    private async Task<List<ReportRow>> RiderRowsAsync(Guid? city, ReportSelection s, CancellationToken ct)
    {
        var trips = Trips(city);
        var riders = await trips.Where(t => t.BookedAt >= s.From && t.BookedAt < s.To).GroupBy(t => t.RiderId)
            .Select(g => new { g.Key, All = g.Count(), Done = g.Count(t => t.Status == TripLifecycleStatus.Completed),
                Cancelled = g.Count(t => t.Status == TripLifecycleStatus.Cancelled) }).OrderBy(g => g.Key).Take(Limit).ToListAsync(ct);
        var complaints = await db.Set<SupportTicket>().AsNoTracking().Where(t => t.RequesterRole == TicketRequesterRole.Rider &&
            t.CreatedAt >= s.From && t.CreatedAt < s.To && (t.TripId == null || trips.Any(x => x.Id == t.TripId)))
            .GroupBy(t => t.RequesterId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return [.. riders.Select(r => new ReportRow(r.Key, "عميل " + r.Key.ToString("N")[..8].ToUpperInvariant(),
            [new("الرحلات المطلوبة", r.All, Count), new("المكتملة", r.Done, Count), new("الملغاة", r.Cancelled, Count), new("الشكاوى", complaints.GetValueOrDefault(r.Key), Count)]))];
    }

    // One more than a file may hold, so the worker sees that the selection is too large.
    private const int Limit = ReportExportWorker.MaxRows + 1;
}
