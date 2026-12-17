using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Safety;
using Nuqla.Application.Trips;
using Nuqla.Domain.Safety;

namespace Nuqla.Infrastructure.Safety;

/// <summary>Explicit participant for a caller-owned context and transaction.</summary>
public sealed class EfTripShareGrantStore(DbContext db) : ITripShareGrantStore
{
    public async Task StageAsync(TripShareGrant grant, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(grant);
        await RequireTripLockAsync(grant.TripId, ct);
        db.Set<TripShareGrant>().Add(grant);
    }

    public async Task<TripShareGrant?> FindCandidateAsync(string? token, CancellationToken ct)
    {
        if (!TripShareGrant.TryGetTokenHash(token, out var hash)) return null;
        return await db.Set<TripShareGrant>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
    }

    public async Task<TripShareGrant?> ReadUnderTripLockAsync(Guid tripId, string? token, CancellationToken ct)
    {
        await RequireTripLockAsync(tripId, ct);
        RequireFlushedGrants(tripId);
        if (!TripShareGrant.TryGetTokenHash(token, out var hash)) return null;
        return await db.Set<TripShareGrant>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.TripId == tripId && x.TokenHash == hash, ct);
    }

    public async Task<int> RevokeUnderLockAsync(Guid tripId, Guid issuerId, DateTimeOffset now, CancellationToken ct)
    {
        await RequireTripLockAsync(tripId, ct);
        RequireFlushedGrants(tripId);
        // Do not resurrect or change the timestamp on replay. Clock rollback
        // must not leave a grant usable. Mutation participates in the caller tx.
        return await db.Set<TripShareGrant>()
            .Where(x => x.TripId == tripId && x.IssuerId == issuerId && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt,
                x => (DateTimeOffset?)(x.CreatedAt > now ? x.CreatedAt : now)), ct);
    }

    private void RequireFlushedGrants(Guid tripId)
    {
        db.ChangeTracker.DetectChanges();
        if (db.ChangeTracker.Entries<TripShareGrant>().Any(e => e.Entity.TripId == tripId &&
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Flush staged grants before this operation.");
    }

    private async Task RequireTripLockAsync(Guid tripId, CancellationToken ct)
    {
        if (tripId == Guid.Empty || db.Database.CurrentTransaction is not { } tx ||
            tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("A caller-owned READ COMMITTED trip transaction is required.");
        var key = TripTransaction.LockKey(tripId);
        var held = await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM pg_locks WHERE locktype = 'advisory'
                AND pid = pg_backend_pid()
                AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                AND granted AND mode = 'ExclusiveLock' AND objsubid = 1
                AND classid::bigint = ((hashtextextended({key}, 0) >> 32) & 4294967295)
                AND objid::bigint = (hashtextextended({key}, 0) & 4294967295)
            ) AS "Value"
            """).SingleAsync(ct);
        if (!held) throw new InvalidOperationException("The canonical trip lock must already be held.");
    }
}
