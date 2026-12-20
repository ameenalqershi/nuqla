using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Pricing;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Pricing;

public sealed class PricingRepository(NuqlaDbContext db) : IPricingRepository
{
    private IQueryable<FareTariff> Tariffs => db.Set<FareTariff>().AsNoTracking();

    public Task<FareTariff?> LatestAsync(Guid tariffId, CancellationToken ct) =>
        Tariffs.Where(x => x.Id == tariffId).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);

    public async Task<FareTariff?> EffectiveAsync(Guid zoneId, Guid categoryId, DateTimeOffset now, CancellationToken ct)
    {
        var effective = Tariffs.Where(x => x.ZoneId == zoneId && x.CategoryId == categoryId && x.EffectiveFrom <= now);
        var candidates = await effective.Where(x => !effective.Any(y => y.Id == x.Id && y.Version > x.Version))
            .Take(2).ToListAsync(ct);
        // Never arbitrarily choose between competing independently provisioned tariffs.
        if (candidates.Count > 1)
            throw new AppFault(409, "state_conflict", "توجد تعرفات متعارضة لهذه الفئة");
        return candidates.SingleOrDefault();
    }

    public async Task<IReadOnlyList<FareTariff>> ListLatestAsync(Guid actor, string permission, DateTimeOffset now,
        Guid? after, int take, CancellationToken ct)
    {
        // A tariff granted for a change is listed too, so its editor can open it.
        var scope = StaffScope.Resources(db, actor, permission, "tariff", now)
            .Union(StaffScope.Resources(db, actor, "prc-01.updatePricing", "tariff", now))
            .Union(StaffScope.Resources(db, actor, "prc-01.requestPricingApproval", "tariff", now));
        return await Tariffs.Where(x => scope.Contains(x.Id) && !Tariffs.Any(y => y.Id == x.Id && y.Version > x.Version) &&
            (after == null || x.Id.CompareTo(after.Value) > 0)).OrderBy(x => x.Id).Take(take).ToListAsync(ct);
    }

    public Task<FareQuote?> FindQuoteAsync(Guid riderId, Guid quoteId, CancellationToken ct) =>
        db.Set<FareQuote>().AsNoTracking().SingleOrDefaultAsync(x => x.RiderId == riderId && x.Id == quoteId, ct);

    public async Task AcquireTariffLockAsync(CancellationToken ct)
    {
        var transaction = db.Database.CurrentTransaction;
        if (transaction is null || transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Pricing requires the caller's READ COMMITTED transaction.");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({PricingService.TariffLock}, 0))", ct);
    }

    public async Task<FareQuote?> LockOwnedQuoteForBookingAsync(Guid riderId, Guid quoteId, CancellationToken ct)
    {
        await AcquireTariffLockAsync(ct);
        var quote = await db.Set<FareQuote>().SingleOrDefaultAsync(x => x.RiderId == riderId && x.Id == quoteId, ct);
        if (quote is not null && db.Entry(quote).State == EntityState.Unchanged)
        {
            await db.Entry(quote).ReloadAsync(ct);
            if (db.Entry(quote).State == EntityState.Detached) return null;
        }
        return quote;
    }

    public void AddTariff(FareTariff tariff) => db.Add(tariff);
    public void AddQuote(FareQuote quote) => db.Add(quote);
    public void AddPresentation(FareQuotePresentation presentation) => db.Add(presentation);
}
