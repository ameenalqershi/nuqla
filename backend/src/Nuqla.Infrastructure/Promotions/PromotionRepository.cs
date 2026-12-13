using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;

namespace Nuqla.Infrastructure.Promotions;

/// <summary>Use the same scoped DbContext as pricing, booking, IUnitOfWork and trip facts.
/// The explicit configuration must be activated by the shared integration owner.</summary>
public sealed class PromotionRepository(DbContext db, IRiderCouponTripFactsSource trips,
    ICouponQuoteFactsSource quotes) : IPromotionCatalogRepository, ICouponBookingRepository, ICouponCheckReader
{
    private IQueryable<VersionedPromotion> Catalog => db.Set<VersionedPromotion>().AsNoTracking();
    private IQueryable<CouponRedemption> Redemptions => db.Set<CouponRedemption>().AsNoTracking();

    public async Task<IReadOnlyList<VersionedPromotion>> ListAsync(DateTimeOffset? riderVisibleAt,
        Guid? after, int take, CancellationToken ct) =>
        await Catalog.Where(p => (riderVisibleAt == null || (p.Enabled && p.ValidFrom <= riderVisibleAt.Value &&
            p.ValidTo > riderVisibleAt.Value)) && (after == null || p.Id.CompareTo(after.Value) > 0))
            .OrderBy(p => p.Id).Take(take).ToListAsync(ct);

    public async Task<VersionedPromotion?> GetAsync(Guid id, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await db.Set<VersionedPromotion>().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row is not null && db.Entry(row).State == EntityState.Unchanged)
        {
            await db.Entry(row).ReloadAsync(ct);
            if (db.Entry(row).State == EntityState.Detached) return null;
        }
        return row;
    }

    public async Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken ct)
    {
        await LockAsync(ct);
        return await Catalog.AnyAsync(x => x.Code == code && (exceptId == null || x.Id != exceptId), ct) ||
            db.ChangeTracker.Entries<VersionedPromotion>().Any(e => e.State == EntityState.Added &&
                e.Entity.Code == code && e.Entity.Id != exceptId);
    }

    public void Add(VersionedPromotion promotion)
    {
        RequireTransaction();
        db.Add(promotion);
    }

    public async Task<CouponBookingSnapshot?> LockAndReadAsync(Guid riderId, Guid quoteId, string code,
        CancellationToken ct)
    {
        await LockAsync(ct);
        return await ReadFactsAsync(riderId, quoteId, code, ct);
    }

    public async Task StageRedemptionAsync(CouponRedemption redemption, CancellationToken ct)
    {
        await LockAsync(ct);
        var pending = Pending();
        if (await Redemptions.AnyAsync(x => x.QuoteId == redemption.QuoteId || x.BookingId == redemption.BookingId ||
                (redemption.ClaimsFirstTrip && x.ClaimsFirstTrip && x.RiderId == redemption.RiderId), ct) ||
            pending.Any(x => x.QuoteId == redemption.QuoteId || x.BookingId == redemption.BookingId ||
                (redemption.ClaimsFirstTrip && x.ClaimsFirstTrip && x.RiderId == redemption.RiderId)))
            throw new AppFault(409, "state_conflict", "القسيمة مستخدمة بالفعل");
        db.Add(redemption);
    }

    public async Task<CouponCheckSnapshot?> ReadAsync(Guid riderId, string code, Guid? quoteId, CancellationToken ct)
    {
        // Preview is nonbinding: read pricing before taking the promotions lock.
        var quote = quoteId is Guid id ? await quotes.ReadOwnedAsync(riderId, id, ct) : null;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await LockAsync(ct);
        var facts = await ReadFactsAsync(riderId, quoteId, code, ct);
        await tx.CommitAsync(ct);
        if (facts is null) return null;
        if (quote is not null && facts.QuoteAlreadyRedeemed) quote = quote with { AlreadyRedeemed = true };
        return new CouponCheckSnapshot(facts.Promotion.Terms, facts.Account, quote, facts.FirstTripAlreadyClaimed);
    }

    private async Task<CouponBookingSnapshot?> ReadFactsAsync(Guid riderId, Guid? quoteId, string code, CancellationToken ct)
    {
        var promotion = await Catalog.SingleOrDefaultAsync(x => x.Code == code, ct);
        if (promotion is null) return null;
        var trip = await trips.ReadAsync(riderId, ct);
        if (trip.RiderId != riderId || trip.CompletedTrips < 0)
            throw new AppFault(503, "storage_unavailable", "تعذر التحقق من أهلية القسيمة");
        var pending = Pending();
        var applied = Redemptions.Where(x => x.PromotionId == promotion.Id);
        var total = checked(await applied.CountAsync(ct) + pending.Count(x => x.PromotionId == promotion.Id));
        var owned = checked(await applied.CountAsync(x => x.RiderId == riderId, ct) +
            pending.Count(x => x.PromotionId == promotion.Id && x.RiderId == riderId));
        var claimed = trip.FirstTripUnavailable ||
            await Redemptions.AnyAsync(x => x.RiderId == riderId && x.ClaimsFirstTrip, ct) ||
            pending.Any(x => x.RiderId == riderId && x.ClaimsFirstTrip);
        var redeemed = quoteId is Guid id && (await Redemptions.AnyAsync(x => x.QuoteId == id, ct) ||
            pending.Any(x => x.QuoteId == id));
        return new CouponBookingSnapshot(promotion, new CouponAccountFacts(riderId, trip.CompletedTrips, total, owned),
            redeemed, claimed);
    }

    private CouponRedemption[] Pending() => db.ChangeTracker.Entries<CouponRedemption>()
        .Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToArray();

    private void RequireTransaction()
    {
        var tx = db.Database.CurrentTransaction;
        if (tx is null || tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Coupon mutations require the caller's READ COMMITTED transaction.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        RequireTransaction();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({PromotionCatalogService.CatalogLock}, 0))", ct);
    }
}
