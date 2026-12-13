using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Promotions;

namespace Nuqla.Infrastructure.Promotions;

/// <summary>Uses the same scoped database context and catalog lock as coupon redemption.
/// Bindings are never updated or deleted by this adapter.</summary>
public sealed class CouponQuoteBindingStore(DbContext db) : PromotionCatalogRepository(db), ICouponQuoteBindingStore
{
    public async Task<QuotedCoupon?> ReadOwnedBindingAsync(Guid riderId, Guid quoteId, CancellationToken ct)
    {
        await LockAsync(ct);
        var pending = Context.ChangeTracker.Entries<QuotedCoupon>()
            .Where(e => e.State == EntityState.Added).Select(e => e.Entity)
            .SingleOrDefault(x => x.QuoteId == quoteId);
        if (pending is not null) return pending.RiderId == riderId ? pending : null;
        return await Context.Set<QuotedCoupon>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.QuoteId == quoteId && x.RiderId == riderId, ct);
    }

    public async Task StageBindingAsync(QuotedCoupon binding, CancellationToken ct)
    {
        await LockAsync(ct);
        var pending = Context.ChangeTracker.Entries<QuotedCoupon>()
            .Where(e => e.State == EntityState.Added).Select(e => e.Entity)
            .SingleOrDefault(x => x.QuoteId == binding.QuoteId);
        var existing = pending ?? await Context.Set<QuotedCoupon>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.QuoteId == binding.QuoteId, ct);
        if (existing is not null)
        {
            if (existing == binding) return;
            throw new AppFault(409, "state_conflict", "ارتباط عرض السعر بالقسيمة غير قابل للتغيير");
        }
        Context.Add(binding);
    }
}
