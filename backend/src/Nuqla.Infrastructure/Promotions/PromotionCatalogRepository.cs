using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;

namespace Nuqla.Infrastructure.Promotions;

/// <summary>Catalog-only storage; no dependency on booking, pricing or trip facts.
/// Explicitly activated with the coordinated schema, using the shared scoped context.</summary>
public class PromotionCatalogRepository(DbContext db) : IPromotionCatalogRepository
{
    protected DbContext Context => db;
    protected IQueryable<VersionedPromotion> Catalog => db.Set<VersionedPromotion>().AsNoTracking();

    public async Task<IReadOnlyList<VersionedPromotion>> ListAsync(DateTimeOffset? riderVisibleAt,
        Guid? after, int take, CancellationToken ct, Guid? rider = null) =>
        // Staff manage the offers to everyone; a personal offer is seen only by its owner.
        await Catalog.Where(p => (p.OwnerId == null || p.OwnerId == rider) && (riderVisibleAt == null || (p.Enabled && p.ValidFrom <= riderVisibleAt.Value &&
            p.ValidTo > riderVisibleAt.Value)) && (after == null || p.Id.CompareTo(after.Value) > 0))
            .OrderBy(p => p.Id).Take(take).ToListAsync(ct);

    public async Task<VersionedPromotion?> GetAsync(Guid id, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await db.Set<VersionedPromotion>().SingleOrDefaultAsync(x => x.Id == id && x.OwnerId == null, ct);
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

    protected void RequireTransaction()
    {
        var tx = db.Database.CurrentTransaction;
        if (tx is null || tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Coupon mutations require the caller's READ COMMITTED transaction.");
    }

    protected async Task LockAsync(CancellationToken ct)
    {
        RequireTransaction();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({PromotionCatalogService.CatalogLock}, 0))", ct);
    }
}
