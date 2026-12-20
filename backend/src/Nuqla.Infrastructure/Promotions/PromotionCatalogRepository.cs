using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Geography;

namespace Nuqla.Infrastructure.Promotions;

/// <summary>Catalog-only storage; no dependency on booking, pricing or trip facts.
/// Explicitly activated with the coordinated schema, using the shared scoped context.
/// With the served cities, a promotion is only placed in one of them.</summary>
public class PromotionCatalogRepository(DbContext db, CaptainRegistrationPolicy? places = null) : IPromotionCatalogRepository
{
    protected DbContext Context => db;
    protected IQueryable<VersionedPromotion> Catalog => db.Set<VersionedPromotion>().AsNoTracking();

    public async Task<IReadOnlyList<VersionedPromotion>> ListAsync(DateTimeOffset? riderVisibleAt,
        Guid? after, int take, CancellationToken ct, Guid? rider = null, PromotionStaffScope? staff = null)
    {
        // Staff manage the offers to everyone of their city; a personal offer is seen only by its owner.
        var rows = Catalog.Where(p => (p.OwnerId == null || p.OwnerId == rider) && (riderVisibleAt == null || (p.Enabled && p.ValidFrom <= riderVisibleAt.Value &&
            p.ValidTo > riderVisibleAt.Value)) && (after == null || p.Id.CompareTo(after.Value) > 0));
        if (staff is not null)
        {
            var scope = Scope(staff);
            rows = rows.Where(p => scope.Contains(p.Id));
        }
        return await rows.OrderBy(p => p.Id).Take(take).ToListAsync(ct);
    }

    public Task<bool> ReachesAsync(PromotionStaffScope staff, Guid promotionId, CancellationToken ct) =>
        Scope(staff).AnyAsync(id => id == promotionId, ct);

    public async Task<IReadOnlyList<Guid>> CitiesAsync(Guid actorId, CancellationToken ct)
    {
        if (db.Model.FindEntityType(typeof(StaffAssignment)) is null) return [];
        var staff = await db.Set<StaffAssignment>().AsNoTracking().Where(a => a.ActorId == actorId)
            .Select(a => new { a.CityId }).SingleOrDefaultAsync(ct);
        if (staff is null) return [];
        // The configured cities, serving ones first; without that list, the cities that have a service zone.
        Guid[] known = places is not null
            ? places.Cities.OrderBy(c => !c.Enabled).ThenBy(c => c.Id).Select(c => c.Id).ToArray()
            : db.Model.FindEntityType(typeof(ServiceZoneRow)) is null ? []
            : await db.Set<ServiceZoneRow>().AsNoTracking().Select(z => z.CityId).Distinct().OrderBy(c => c).ToArrayAsync(ct);
        if (staff.CityId is not { } own) return known;
        return places is null || known.Contains(own) ? [own] : [];
    }

    private IQueryable<Guid> Scope(PromotionStaffScope staff) =>
        StaffScope.Resources(db, staff.ActorId, staff.Permission, "promotion", staff.Now);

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
