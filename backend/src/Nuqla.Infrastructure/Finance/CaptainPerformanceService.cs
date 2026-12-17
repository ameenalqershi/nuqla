using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Finance;

/// <summary>What a captain may know about their own work, with the definitions of the staff captain report.
/// A rate without anything to measure is absent, never zero.</summary>
public sealed class CaptainPerformanceService(NuqlaDbContext db, TimeProvider clock, CashEarningsPolicy policy)
{
    private static readonly TimeSpan Yemen = TimeSpan.FromHours(3);

    public async Task<CaptainPerformance> ReadAsync(AuthenticatedActor actor, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        RequireCaptain(actor);
        if (from is null != to is null) throw AppFault.Invalid("حدد بداية ونهاية الفترة معًا");
        var now = clock.GetUtcNow();
        var today = new DateTimeOffset(now.ToOffset(Yemen).Date, Yemen).ToUniversalTime();
        // Today and the six days before it.
        var begin = (from ?? today.AddDays(-6)).ToUniversalTime();
        var end = (to ?? now).ToUniversalTime();
        if (begin >= end || end > now || end - begin > TimeSpan.FromDays(31)) throw AppFault.Invalid("الفترة غير صالحة");
        var days = new List<string>();
        for (var day = begin.ToOffset(Yemen).Date; day <= end.ToOffset(Yemen).Date; day = day.AddDays(1)) days.Add(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var current = await RatesAsync(actor.Id, begin, end, ct);
        var before = await RatesAsync(actor.Id, begin - (end - begin), begin, ct);
        var rating = await db.Set<TripParticipantRating>().AsNoTracking().Where(r => r.RecipientId == actor.Id && r.ActorRole == "rider").AverageAsync(r => (double?)r.Score, ct);
        var done = (await Completed(actor.Id, begin, end).Select(t => t.CompletedAt!.Value).ToListAsync(ct))
            .CountBy(at => at.ToOffset(Yemen).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToDictionary();
        var (trips, net) = await MoneyAsync(actor.Id, today, now, ct);
        var month = await Completed(actor.Id, now.AddDays(-30), now).CountAsync(ct);
        await tx.CommitAsync(ct);
        var (tier, next) = Tier(month, rating);
        return new(trips, new(net, "YER"), days.Select(d => new Metric(d, done.GetValueOrDefault(d), "trips")).ToArray(), begin, end,
            rating is { } mean ? Math.Round(mean, 1, MidpointRounding.AwayFromZero) : null,
            current.Accepted, current.Cancelled, current.Completed, current.Accepted - before.Accepted, current.Cancelled - before.Cancelled,
            Tier: tier, TierTrips: month, NextTierTrips: next);
    }

    /// <summary>Recognition only: trips of the last 30 days together with the riders' rating. It changes no
    /// commission, and a captain nobody has rated yet starts at bronze.</summary>
    public static (string Tier, int? NextTrips) Tier(int trips, double? rating) => (trips, rating ?? 0) switch
    {
        ( >= 200, >= 4.8) => ("platinum", null),
        ( >= 120, >= 4.6) => ("gold", 200),
        ( >= 50, >= 4.4) => ("silver", 120),
        _ => ("bronze", 50),
    };

    /// <summary>The last stretch of work that ended: from going online until going offline.</summary>
    public async Task<ShiftSummary> LastShiftAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        RequireCaptain(actor);
        await using var tx = await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey, ct);
        var duty = db.Set<DutyObservation>().AsNoTracking().Where(o => o.CaptainId == actor.Id);
        // Offline may be observed more than once in a row; the shift ended at the first of them.
        var last = await duty.Where(o => o.State != DutyState.Offline && duty.Any(x => x.State == DutyState.Offline && x.Version > o.Version))
            .MaxAsync(o => (long?)o.Version, ct);
        if (last is null) throw AppFault.Missing();
        var end = await duty.Where(o => o.Version > last && o.State == DutyState.Offline).OrderBy(o => o.Version).Select(o => o.ObservedAt).FirstAsync(ct);
        var before = await duty.Where(o => o.Version < last && o.State == DutyState.Offline).MaxAsync(o => (long?)o.Version, ct) ?? 0;
        var start = await duty.Where(o => o.Version > before).OrderBy(o => o.Version).Select(o => o.ObservedAt).FirstAsync(ct);
        if (start >= end) throw AppFault.Missing();
        // The history reads at most a month; nobody works longer without a break.
        if (end - start > TimeSpan.FromDays(31)) start = end.AddDays(-31);
        var online = await new DutyHistoryReader(db, clock).ReadUnderFleetLockAsync(actor.Id, start, end, policy.PresenceLimit, ct);
        var (trips, net) = await MoneyAsync(actor.Id, start, end, ct);
        await tx.CommitAsync(ct);
        return new(trips, (int)decimal.Floor(online.ObservedOnlineSeconds / 60), new(net, "YER"), start, end);
    }

    private sealed record Rates(int? Accepted, int? Cancelled, int? Completed);

    private async Task<Rates> RatesAsync(Guid captain, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var offers = db.Set<DispatchOffer>().AsNoTracking().Where(o => o.CaptainId == captain && o.IssuedAt >= from && o.IssuedAt < to);
        var accepted = await offers.CountAsync(o => o.State == DispatchOfferState.Accepted, ct);
        var missed = await offers.CountAsync(o => o.State == DispatchOfferState.Rejected || o.State == DispatchOfferState.Expired, ct);
        var assigned = db.Set<TripLifecycle>().AsNoTracking().Where(t => t.CaptainId == captain && t.AssignedAt >= from && t.AssignedAt < to);
        var all = await assigned.CountAsync(ct);
        var dropped = await assigned.CountAsync(t => t.Status == TripLifecycleStatus.Cancelled &&
            db.Set<TripCancellationQuote>().Any(q => q.Id == t.CancellationQuoteId && q.ActorRole == "captain"), ct);
        var completed = await assigned.CountAsync(t => t.Status == TripLifecycleStatus.Completed, ct);
        var ended = await assigned.CountAsync(t => t.Status == TripLifecycleStatus.Completed || t.Status == TripLifecycleStatus.Cancelled || t.Status == TripLifecycleStatus.NoShow, ct);
        return new(Share(accepted, accepted + missed), Share(dropped, all), Share(completed, ended));
    }

    private static int? Share(int part, int whole) => whole == 0 ? null : (int)(10000L * part / whole);

    private IQueryable<TripLifecycle> Completed(Guid captain, DateTimeOffset from, DateTimeOffset to) => db.Set<TripLifecycle>().AsNoTracking()
        .Where(t => t.CaptainId == captain && t.Status == TripLifecycleStatus.Completed && t.CompletedAt >= from && t.CompletedAt <= to);

    /// <summary>Completed cash trips, whether or not the cash was confirmed yet.</summary>
    private async Task<(int Trips, long Net)> MoneyAsync(Guid captain, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var rows = Completed(captain, from, to).Where(t => t.PaymentMethodId == InitialCashPolicy.MethodId && t.FinalFareMinor != null && t.FinalCommissionMinor != null);
        return (await rows.CountAsync(ct), await rows.SumAsync(t => t.FinalFareMinor!.Value - t.FinalCommissionMinor!.Value, ct));
    }

    private static void RequireCaptain(AuthenticatedActor actor) { if (actor.Role != "captain" || actor.Id == Guid.Empty) throw AppFault.Forbidden(); }
}
