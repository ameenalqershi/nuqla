using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;

namespace Nuqla.Infrastructure.Reporting;

public sealed partial class LiveReportSource
{
    /// <summary>Money collected in the period (today when none is given), the last seven
    /// days, and every commission settlement that captains still owe or have paid.</summary>
    public async Task<FinancialDashboard> FinancialAsync(AuthenticatedActor actor, Guid? cityId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        if (actor.Role != "control" || !await MayAsync()) throw AppFault.Forbidden();
        if ((from is null) != (to is null) || from >= to) throw AppFault.Invalid("الفترة غير صالحة");
        var city = (await StaffAsync(actor.Id, ct)).City ?? cityId;
        var now = clock.GetUtcNow();
        var begin = (from ?? Start(LocalDay(now))).ToUniversalTime();
        var end = (to ?? now).ToUniversalTime();
        Bounded(begin, end);
        var result = await ReadAsync(async () =>
        {
            var trips = Trips(city);
            var sum = Total(await CollectionsAsync(trips, begin, end, ct));
            var today = LocalDay(now);
            var first = Start(today.AddDays(-6));
            var week = await CollectionsAsync(trips, first, now, ct);
            var booked = await trips.Where(t => t.BookedAt >= first && t.BookedAt <= now).Select(t => t.BookedAt).ToListAsync(ct);
            var daily = Enumerable.Range(-6, 7).Select(i => today.AddDays(i)).Select(day => new DailyEarnings(
                day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), new(Total(week.Where(m => LocalDay(m.At) == day)).Gross, Currency),
                booked.Count(at => LocalDay(at) == day), 0)).ToArray();
            var captains = Captains(city);
            var settlements = db.Set<CashSettlementDraft>().AsNoTracking().Where(d => captains.Contains(d.CaptainId));
            var paid = db.Set<CashRemittance>().AsNoTracking();
            var owed = await settlements.Where(d => d.CommissionMinor > d.DiscountMinor + d.BonusMinor && !paid.Any(r => r.SettlementId == d.Id)).SumAsync(d => d.CommissionMinor - d.DiscountMinor - d.BonusMinor, ct);
            var received = await paid.Where(r => r.AmountMinor > 0 && captains.Contains(r.CaptainId)).SumAsync(r => r.AmountMinor, ct);
            var payments = db.Set<PaymentOperation>().AsNoTracking().Where(p => trips.Any(t => t.Id == p.TripId));
            // Electronic money first in the split, so both always add up to the whole.
            var electronic = sum.Gross == 0 ? 0 : (int)Math.Round(10000m * (sum.Gross - sum.Cash) / sum.Gross, MidpointRounding.AwayFromZero);
            return new FinancialDashboard(new(sum.Gross, Currency), new(sum.Commission, Currency), new(sum.Cash, Currency), new(sum.Gross - sum.Cash, Currency),
                sum.Gross == 0 ? 0 : 10000 - electronic, electronic, daily, new(owed, Currency), new(received, Currency),
                await trips.CountAsync(t => t.CashConfirmedAt != null && (db.Set<CaptainEarning>().Any(e => e.TripId == t.Id) ||
                    payments.Any(p => p.TripId == t.Id && p.Kind == PaymentKind.Fare && p.Status != PaymentStatus.Failed)), ct),
                await payments.CountAsync(p => p.Status == PaymentStatus.Failed && p.CreatedAt >= begin && p.CreatedAt < end, ct),
                await db.Set<Nuqla.Domain.Payments.RefundRequest>().CountAsync(r => r.Status == RefundStatus.Pending && trips.Any(t => t.Id == r.TripId), ct));
        }, ct);
        return await MayAsync() ? result : throw AppFault.Forbidden();

        async Task<bool> MayAsync()
        {
            var current = await sessions.ReadCurrentAsync(actor.Id, actor.SessionId, ct);
            if (current is null || !current.Permissions.Contains("fin-01.getFinancialDashboard", StringComparer.Ordinal)) return false;
            var staff = await StaffAsync(actor.Id, ct);
            return staff.Found && (cityId is null || (staff.City is null || staff.City == cityId) && places.Cities.Any(c => c.Id == cityId));
        }
    }
}
