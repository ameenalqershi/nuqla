using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Pricing;
using Nuqla.Domain.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Pricing;

/// <summary>Qualification-only read fence; no external eligibility or provider I/O.
/// Protects category rows even from writers outside the fleet advisory protocol.</summary>
public sealed class PricingFleetCommitGuard(NuqlaDbContext db, IFleetCatalogStore catalog)
    : IPricingFleetCommitGuard
{
    public async Task RequireCurrentAsync(Guid categoryId, long categoryVersion, int seats, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not { } transaction ||
            transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("A caller-owned READ COMMITTED transaction is required.");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({FleetTransaction.LockKey}, 0))", ct);
        if (db.ChangeTracker.Entries<FleetCategory>().Any(e =>
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Do not stage category changes in a quote transaction.");
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE fleet.vehicle_categories IN SHARE MODE", ct);
        var current = await catalog.ReadCategoryAsync(categoryId, ct);
        if (current is null || !current.Enabled || current.Version != categoryVersion || current.Seats != seats)
            throw new AppFault(409, "state_conflict", "تغيرت فئة المركبة أو سعتها");
    }
}
