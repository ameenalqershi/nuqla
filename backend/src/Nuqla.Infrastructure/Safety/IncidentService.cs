using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Support;
using Report = Nuqla.Domain.Safety.Incident;
using StoredQuote = Nuqla.Domain.Pricing.FareQuote;
using Wire = Nuqla.Contracts.V1.Incident;

namespace Nuqla.Infrastructure.Safety;

/// <summary>Metres beyond the quoted road distance before a running trip raises an alert.</summary>
public sealed record RouteDeviationPolicy(int MarginMeters);

/// <summary>Safety reports from riders and captains, handled by the staff of their city.
/// Every new report is sent to that staff in the same transaction that stores it.</summary>
public sealed class IncidentService(NuqlaDbContext db, IIdempotentCommand commands, RouteDeviationPolicy deviation, TimeProvider clock)
{
    private const string Kind = "incident", List = "saf-01.listIncidents", Read = "saf-01.getIncident",
        Decide = "saf-01.resolveIncident", Assign = "saf-01.assignIncident", Summary = "saf-01.getSafetySummary";
    private const int MaximumOpen = 10;

    public Task<Wire> CreateAsync(AuthenticatedActor actor, IncidentInput input, string key, CancellationToken ct)
    {
        if (actor.Role is not ("rider" or "captain")) throw AppFault.Forbidden();
        if (input.Category is not (Report.Sos or Report.Accident or Report.Other) || input.TripId == Guid.Empty)
            throw AppFault.Invalid("نوع البلاغ غير صالح");
        if (input.AttachmentIds is { Count: > 0 }) throw AppFault.Invalid("أرفق الصور في تذكرة دعم. البلاغ الأمني لا يقبل المرفقات");
        return commands.ExecuteAsync(actor.Id, "createIncident", key, input, "safety:reporter:" + actor.Id, async () =>
        {
            await SafetyActor.RequireAsync(db, clock, actor, ct);
            if (input.TripId is { } trip && !await db.Set<TripLifecycle>().AnyAsync(t => t.Id == trip &&
                    (actor.Role == "rider" ? t.RiderId == actor.Id : t.CaptainId == actor.Id), ct)) throw AppFault.Missing();
            var place = input.Location ?? await PlaceAsync(input.TripId, ct);
            var open = db.Set<Report>().Where(i => i.ReporterId == actor.Id && i.Status != IncidentStatus.Resolved);
            var now = Now();
            Report? report = null;
            try
            {
                // Pressing for help again must not bury the first report under copies of it.
                if (input.Category == Report.Sos && await open.FirstOrDefaultAsync(i => i.Category == Report.Sos && i.TripId == input.TripId, ct) is { } same)
                    (report = same).Repeat(place?.Latitude, place?.Longitude, now);
                else if (input.Category != Report.Sos && await open.CountAsync(i => i.Category != Report.Sos, ct) >= MaximumOpen)
                    throw new AppFault(409, "state_conflict", "لديك بلاغات كثيرة قيد المتابعة. انتظر رد فريق السلامة");
                else db.Add(report = new Report(input.Category, input.Description, now, actor.Id, actor.Role, input.TripId,
                    place?.Latitude, place?.Longitude));
            }
            catch (ArgumentException) { throw AppFault.Invalid("بيانات البلاغ غير صالحة"); }
            var added = report.Version == 1;
            await db.SaveChangesAsync(ct);
            if (added) { await TellStaffAsync(report, ct); await db.SaveChangesAsync(ct); }
            return new Wire(report.Id, Name(report.Status), report.Category, report.CreatedAt, report.Version, report.Reference, report.UpdatedAt, report.TripId);
        }, ct);
    }

    public async Task<IncidentPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, string? category, string? status, CancellationToken ct)
    {
        if (limit is < 1 or > 100 || category is not (null or Report.Sos or Report.Accident or Report.RouteDeviation or Report.Other) ||
            status is not (null or "active" or "open" or "investigating" or "resolved")) throw AppFault.Invalid("معايير البحث غير صالحة");
        await using var tx = await BeginAsync(actor, List, ct);
        var scope = StaffScope.Resources(db, actor.Id, List, Kind, clock.GetUtcNow());
        var query = db.Set<Report>().AsNoTracking().Where(i => scope.Contains(i.Id));
        if (category is not null) query = query.Where(i => i.Category == category);
        if (status == "active") query = query.Where(i => i.Status != IncidentStatus.Resolved);
        else if (status is not null) { var state = Enum.Parse<IncidentStatus>(status, true); query = query.Where(i => i.Status == state); }
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var id) || await db.Set<Report>().AsNoTracking()
                    .SingleOrDefaultAsync(i => i.Id == id && scope.Contains(i.Id), ct) is not { } last) throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            query = query.Where(i => i.CreatedAt < last.CreatedAt || i.CreatedAt == last.CreatedAt && i.Id.CompareTo(last.Id) < 0);
        }
        var rows = await query.OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id).Take(limit + 1).ToListAsync(ct);
        var staff = rows.Select(r => r.AssignedStaffId).OfType<Guid>().Distinct().ToArray();
        var names = await db.Set<UserAccount>().AsNoTracking().Where(a => staff.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.FullName, ct);
        var items = rows.Take(limit).Select(r => Project(r, r.AssignedStaffId is { } s ? names.GetValueOrDefault(s) : null)).ToArray();
        await tx.CommitAsync(ct);
        return new(items, rows.Count > limit ? items[^1].Id.ToString("N") : null);
    }

    public async Task<SafetySummary> SummaryAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        await using var tx = await BeginAsync(actor, Summary, ct);
        var scope = StaffScope.Resources(db, actor.Id, Summary, Kind, clock.GetUtcNow());
        var counts = await db.Set<Report>().AsNoTracking().Where(i => i.Status != IncidentStatus.Resolved && scope.Contains(i.Id))
            .GroupBy(i => i.Category).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        await tx.CommitAsync(ct);
        // Nothing detects suspicious payments yet; the app says so instead of showing this zero.
        return new(counts.GetValueOrDefault(Report.Sos), counts.GetValueOrDefault(Report.RouteDeviation), 0);
    }

    public async Task<Wire> GetAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        if (id == Guid.Empty) throw AppFault.Invalid("معرف البلاغ غير صحيح");
        await using var tx = await new EfUnitOfWork(db).BeginAsync(LockKey(id), ct);
        await new PostgresResourceAuthorization(db, clock).RequireAsync(actor, Read, Kind, id, ct);
        var result = await DetailAsync(await db.Set<Report>().AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, ct) ?? throw AppFault.Missing(), ct);
        await tx.CommitAsync(ct);
        return result;
    }

    public Task<Wire> AssignAsync(AuthenticatedActor actor, Guid id, IncidentAssignment input, long version, string key, CancellationToken ct) =>
        ChangeAsync(actor, id, Assign, "assignIncident", "incident.assign", input, version, key, async (report, now) =>
        {
            await RequireStaffAsync(input.StaffId, id, ct);
            report.Assign(input.StaffId, now);
        }, ct);

    public Task<Wire> DecideAsync(AuthenticatedActor actor, Guid id, IncidentDecision input, long version, string key, CancellationToken ct)
    {
        var known = (input.Decision, input.ReasonCode) is ("investigate", "under_review") or ("escalate", "escalated") or
            ("resolve", "handled" or "false_alarm" or "authorities");
        if (!known || input.Decision != "investigate" && string.IsNullOrWhiteSpace(input.Notes) || input.Notes?.Length > 2000)
            throw AppFault.Invalid("اختر القرار واكتب سببه");
        if (input.Decision == "escalate" && (input.AssignedStaffId is null || input.AssignedStaffId == actor.Id))
            throw AppFault.Invalid("اختر الموظف الذي يُصعَّد إليه البلاغ");
        return ChangeAsync(actor, id, Decide, "resolveIncident", "incident." + input.Decision, input, version, key, async (report, now) =>
        {
            var staff = input.AssignedStaffId ?? report.AssignedStaffId ?? actor.Id;
            if (staff != actor.Id && staff != report.AssignedStaffId) await RequireStaffAsync(staff, id, ct);
            report.Decide(staff, input.Decision == "resolve", input.ReasonCode, string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes, now);
            if (report is { Status: IncidentStatus.Resolved, ReporterId: { } reporter })
                await TellAsync([reporter], "أُغلق بلاغك " + report.Reference, "راجع فريق السلامة بلاغك وأغلقه. للمتابعة افتح تذكرة دعم.",
                    "Report " + report.Reference + " closed", "The safety team reviewed and closed your report. Open a support ticket to follow up.", report, ct);
        }, ct);
    }

    /// <summary>A road never takes a car further than its own length from both ends together.
    /// Beyond that length plus a margin, the captain has certainly left the quoted road.</summary>
    public async Task<int> DetectDeviationsAsync(CancellationToken ct)
    {
        var now = Now();
        await using var tx = await new EfUnitOfWork(db).BeginAsync("safety:deviation", ct);
        var rows = await (from trip in db.Set<TripLifecycle>().AsNoTracking()
            join seen in db.Set<CaptainLocationRow>().AsNoTracking() on trip.CaptainId equals (Guid?)seen.CaptainId
            join quote in db.Set<StoredQuote>().AsNoTracking() on trip.QuoteId equals quote.Id
            where trip.Status == TripLifecycleStatus.InProgress && seen.RecordedAt >= trip.StartedAt && seen.RecordedAt > now.AddMinutes(-5) &&
                !db.Set<Report>().Any(i => i.TripId == trip.Id && i.Category == Report.RouteDeviation)
            select new { trip, seen, quote.DistanceMeters }).ToListAsync(ct);
        var found = new List<Report>();
        foreach (var row in rows)
        {
            var point = new GeoCoordinate(row.seen.Latitude, row.seen.Longitude);
            var away = point.DistanceMetersTo(row.trip.PickupPoint) + point.DistanceMetersTo(row.trip.DestinationPoint) - 2 * row.seen.AccuracyMeters;
            if (away <= row.DistanceMeters * 1.25 + deviation.MarginMeters) continue;
            found.Add(new Report(Report.RouteDeviation, "ابتعد الكابتن عن مسار الرحلة المتوقع. تنبيه تلقائي من موقع الكابتن.", now, null, null,
                row.trip.Id, point.Latitude, point.Longitude));
        }
        if (found.Count == 0) return 0;
        db.AddRange(found);
        await db.SaveChangesAsync(ct);
        foreach (var report in found) await TellStaffAsync(report, ct);
        await tx.CommitAsync(ct);
        return found.Count;
    }

    private Task<Wire> ChangeAsync(AuthenticatedActor actor, Guid id, string permission, string operation, string action, object input, long version,
        string key, Func<Report, DateTimeOffset, Task> change, CancellationToken ct)
    {
        if (id == Guid.Empty || version < 1) throw AppFault.Invalid("بيانات البلاغ غير صالحة");
        if (actor.Role != "control" || !actor.Permissions.Contains(permission, StringComparer.Ordinal)) throw AppFault.Forbidden();
        return commands.ExecuteAsync(actor.Id, operation, key, new { id, version, input }, LockKey(id), async () =>
        {
            await new PostgresResourceAuthorization(db, clock).RequireAsync(actor, permission, Kind, id, ct);
            var report = await db.Set<Report>().SingleOrDefaultAsync(i => i.Id == id, ct) ?? throw AppFault.Missing();
            if (report.Version != version) throw AppFault.Version();
            if (report.Status == IncidentStatus.Resolved) throw new AppFault(409, "state_conflict", "البلاغ مغلق");
            var (now, before, previous) = (Now(), await DescribeAsync(report, ct), report.AssignedStaffId);
            try { await change(report, now); }
            catch (ArgumentException) { throw AppFault.Invalid("بيانات القرار غير صالحة"); }
            db.Add(new AuditEntry(actor.Id, action, Kind, id, before, await DescribeAsync(report, ct), now));
            if (report.AssignedStaffId is { } staff && staff != previous && staff != actor.Id && report.Status != IncidentStatus.Resolved)
                await TellAsync([staff], "بلاغ أمني مُسند إليك", report.Reference + " • افتح مركز الأمان لمتابعته.",
                    "Safety report assigned to you", report.Reference + " is waiting in the safety centre.", report, ct);
            await db.SaveChangesAsync(ct);
            return await DetailAsync(report, ct);
        }, ct);
    }

    private async Task RequireStaffAsync(Guid staff, Guid incident, CancellationToken ct)
    {
        if (!await db.Set<UserAccount>().AnyAsync(a => a.Id == staff && a.Role == "control" && a.Status == "active" && a.Permissions.Contains(Decide), ct) ||
            !await StaffScope.Resources(db, staff, Decide, Kind, clock.GetUtcNow()).AnyAsync(i => i == incident, ct))
            throw AppFault.Invalid("هذا الموظف لا يستطيع متابعة البلاغ");
    }

    // During a trip the captain's newest position is where both people are.
    private async Task<GeoPoint?> PlaceAsync(Guid? trip, CancellationToken ct)
    {
        var since = clock.GetUtcNow().AddMinutes(-5);
        return await (from t in db.Set<TripLifecycle>().AsNoTracking()
            join seen in db.Set<CaptainLocationRow>().AsNoTracking() on t.CaptainId equals (Guid?)seen.CaptainId
            where t.Id == trip && t.Status == TripLifecycleStatus.InProgress && seen.RecordedAt >= t.StartedAt && seen.RecordedAt > since
            select new GeoPoint(seen.Latitude, seen.Longitude)).SingleOrDefaultAsync(ct);
    }

    private async Task<string> DescribeAsync(Report r, CancellationToken ct)
    {
        var staff = r.AssignedStaffId is { } id ? await db.Set<UserAccount>().AsNoTracking().Where(a => a.Id == id).Select(a => a.FullName).SingleAsync(ct) : "دون مسؤول";
        var state = r.Status switch { IncidentStatus.Open => "جديد", IncidentStatus.Investigating => "قيد المتابعة", _ => "مغلق" };
        return $"{r.Reference} • {state} • {staff}" + (r.DecisionNotes is null ? "" : " • " + r.DecisionNotes);
    }

    private async Task<Wire> DetailAsync(Report r, CancellationToken ct)
    {
        var trip = r.TripId is { } id ? await db.Set<TripLifecycle>().AsNoTracking().SingleAsync(t => t.Id == id, ct) : null;
        // An automatic alert has no reporter: the person to call is the rider in the car.
        var contact = await db.Set<UserAccount>().AsNoTracking().SingleAsync(a => a.Id == (r.ReporterId ?? trip!.RiderId), ct);
        var staff = r.AssignedStaffId is { } s ? await db.Set<UserAccount>().AsNoTracking().Where(a => a.Id == s).Select(a => a.FullName).SingleAsync(ct) : null;
        return Project(r, staff) with { ContactRole = contact.Role, ContactName = contact.FullName.Length == 0 ? null : contact.FullName, ContactPhone = contact.Phone };
    }

    private static Wire Project(Report r, string? staff) => new(r.Id, Name(r.Status), r.Category, r.CreatedAt, r.Version, r.Reference, r.UpdatedAt,
        r.TripId, r.AssignedStaffId, r.TripId is { } trip ? "NU-" + trip.ToString("N") : null, string.IsNullOrEmpty(staff) ? null : staff,
        r.Description, r.Latitude is { } lat && r.Longitude is { } lon ? new GeoPoint(lat, lon) : null,
        DecisionReason: r.DecisionReason, DecisionNotes: r.DecisionNotes);

    private async Task TellStaffAsync(Report r, CancellationToken ct)
    {
        Guid? city = r.TripId is { } trip
            ? await (from t in db.Set<TripLifecycle>() join z in db.Set<ServiceZoneRow>() on t.ZoneId equals z.Id where t.Id == trip select (Guid?)z.CityId).SingleOrDefaultAsync(ct)
            : await db.Set<CaptainRegistrationRecord>().Where(c => c.CaptainId == r.ReporterId).Select(c => (Guid?)c.CityId).SingleOrDefaultAsync(ct);
        var everyone = r.TripId is null && r.ReporterRole == "rider";
        var staff = await (from a in db.Set<UserAccount>() join s in db.Set<StaffAssignment>() on a.Id equals s.ActorId
            where a.Role == "control" && a.Status == "active" && a.Permissions.Contains(List) && (everyone || s.CityId == null || s.CityId == city)
            select a.Id).ToListAsync(ct);
        var (title, english) = r.Category switch
        {
            Report.Sos => ("بلاغ طوارئ جديد", "New SOS report"), Report.RouteDeviation => ("انحراف عن مسار رحلة", "Trip left its route"),
            _ => ("بلاغ أمني جديد", "New safety report"),
        };
        await TellAsync(staff, title, r.Reference + " • افتح مركز الأمان الآن.", english, r.Reference + " is waiting in the safety centre.", r, ct);
    }

    // The text never says who reported, where, or what happened: push shows it on a locked phone.
    private async Task TellAsync(IReadOnlyList<Guid> to, string title, string body, string englishTitle, string englishBody, Report r, CancellationToken ct)
    {
        var store = new SupportNoticeStore(db);
        foreach (var person in to)
            if (await store.GetActivePreferencesAsync(person, ct) is { } p)
                store.Stage(new RecipientNotice(person, p.Language == "en" ? englishTitle : title, p.Language == "en" ? englishBody : body,
                    "safety", r.UpdatedAt, r.Id, Kind), p.PushEnabled);
    }

    private async Task<IWorkTransaction> BeginAsync(AuthenticatedActor actor, string permission, CancellationToken ct)
    {
        if (actor.Role != "control" || !actor.Permissions.Contains(permission, StringComparer.Ordinal)) throw AppFault.Forbidden();
        var tx = await new EfUnitOfWork(db).BeginAsync("safety:read:" + actor.Id, ct);
        try { await SafetyActor.RequireAsync(db, clock, actor, ct, permission); return tx; }
        catch { await tx.DisposeAsync(); throw; }
    }

    private DateTimeOffset Now() { var now = clock.GetUtcNow(); return now.AddTicks(-(now.UtcTicks % 10)); }
    private static string LockKey(Guid id) => "safety:incident:" + id;
    private static string Name(IncidentStatus s) => s switch { IncidentStatus.Open => "open", IncidentStatus.Investigating => "investigating", _ => "resolved" };
}
