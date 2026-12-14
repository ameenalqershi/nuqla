using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Geography;
using Nuqla.Domain.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Fleet;

namespace Nuqla.Infrastructure.Geography;

public sealed class PostgresPickupLocationReadFence(NuqlaDbContext db) : IPickupLocationReadFence
{
    public async Task<LocationObservation?> LockLatestAsync(Guid captainId,CancellationToken ct)
    {
        // Reuse the fleet participant's canonical lock verification; do not
        // acquire the fleet lock here, which could invert the caller's order.
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        await new TrackingRepository(db).RequireWriteTransactionAsync(captainId,ct);
        if(db.ChangeTracker.Entries<CaptainLocationRow>().Any(e=>e.Entity.CaptainId==captainId &&
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Do not stage GPS writes in an assignment evidence transaction.");
        // Lock the persisted row against concurrent UPDATE/DELETE, including
        // maintenance writers which do not participate in the advisory lock.
        // No row means no assignable GPS evidence; never trust an absent row.
        var rows=await db.Set<CaptainLocationRow>().FromSqlInterpolated($"""
            SELECT * FROM geography.captain_locations
            WHERE "CaptainId" = {captainId}
            FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        return rows.SingleOrDefault()?.ToDomain();
    }
}
