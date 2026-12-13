using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Pricing;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Pricing;

/// <summary>Qualification-only read fence; no external eligibility or provider I/O.
/// Protects category rows even from writers outside the fleet advisory protocol.</summary>
public sealed class PricingFleetCommitGuard(NuqlaDbContext db, FleetDispatchService fleet)
    : IPricingFleetCommitGuard
{
    public async Task RequireCurrentAsync(Guid categoryId, long categoryVersion, int seats, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not { } transaction ||
            transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("A caller-owned READ COMMITTED transaction is required.");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({FleetTransaction.LockKey}, 0))", ct);
        // CAP owns the table fence and committed read; do not duplicate its SQL.
        var current = await fleet.RequireCurrentCategoryAsync(categoryId, seats, categoryVersion, ct);
        if (current.Seats != seats)
            throw new AppFault(409, "state_conflict", "تغيرت فئة المركبة أو سعتها");
    }
}
