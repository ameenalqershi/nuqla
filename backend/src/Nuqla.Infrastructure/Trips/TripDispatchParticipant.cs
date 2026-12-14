using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Trips;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Reads persisted trip facts and stages only the TRP half of assignment.
/// DSP must independently prove offer, actor, fleet and GPS evidence before commit.
/// Not registered in the production host.</summary>
public sealed class TripDispatchParticipant(NuqlaDbContext db, TimeProvider clock) : ITripDispatchParticipant
{
    public async Task<DispatchableTripFacts?> ReadDispatchableAsync(Guid tripId, CancellationToken ct)
    {
        if (tripId == Guid.Empty) return null;
        var trip = await db.Set<TripLifecycle>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == tripId && x.Status == TripLifecycleStatus.Searching, ct);
        return trip is null ? null : new(trip.Id, trip.RiderId, trip.Version, "searching",
            trip.PickupPoint, trip.CategoryId, trip.Passengers);
    }

    public async Task<long> StageAssignmentAsync(Guid tripId, long expectedTripVersion, Guid captainId,
        Guid offerId, DateTimeOffset assignedAt, CancellationToken ct)
    {
        if (tripId == Guid.Empty || captainId == Guid.Empty || offerId == Guid.Empty || expectedTripVersion < 1)
            throw AppFault.Invalid("بيانات إسناد الرحلة غير صحيحة");
        await RequireTripLockAsync(tripId, ct);
        var set = db.Set<TripLifecycle>();
        var local = set.Local.SingleOrDefault(x => x.Id == tripId);
        if (local is not null)
        {
            var entry = db.Entry(local);
            if (entry.State != EntityState.Unchanged)
                throw new InvalidOperationException("A trip mutation is already staged.");
            await entry.ReloadAsync(ct);
        }
        var trip = await set.SingleOrDefaultAsync(x => x.Id == tripId, ct) ?? throw AppFault.Missing();
        if (trip.Version != expectedTripVersion) throw AppFault.Version();
        if (assignedAt > clock.GetUtcNow()) throw AppFault.Invalid("وقت الإسناد غير صحيح");
        try { trip.Assign(expectedTripVersion, captainId, offerId, assignedAt); }
        catch (InvalidOperationException)
        {
            throw new AppFault(409, "state_conflict", "الرحلة لم تعد متاحة للإسناد");
        }
        return trip.Version;
    }

    private async Task RequireTripLockAsync(Guid tripId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not { } tx ||
            tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Trip assignment requires a caller-owned READ COMMITTED transaction.");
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
        if (!held) throw new InvalidOperationException("The trip resource lock must already be held.");
    }
}
