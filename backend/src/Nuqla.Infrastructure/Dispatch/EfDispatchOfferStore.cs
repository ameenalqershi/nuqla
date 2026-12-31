using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Common;
using Nuqla.Application.Trips;
using Nuqla.Domain.Dispatch;

namespace Nuqla.Infrastructure.Dispatch;

public sealed class EfDispatchOfferStore(DbContext db) : IDispatchOfferStore
{
    public async Task StageNewAsync(DispatchOffer offer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(offer);
        await RequireTripLockAsync(offer.TripId, ct);
        if (offer.State != DispatchOfferState.Pending || offer.Version != 1)
            throw new InvalidOperationException("Only a new pending offer may be staged.");
        if (await db.Set<DispatchOffer>().AnyAsync(x => x.TripId == offer.TripId &&
            x.TripVersion == offer.TripVersion &&
            (x.State == DispatchOfferState.Accepted ||
             (x.CaptainId == offer.CaptainId && x.State == DispatchOfferState.Pending)), ct))
            throw new AppFault(409, "state_conflict", "يوجد عرض قائم لهذا الإصدار من الرحلة");
        db.Add(offer);
    }

    public async Task StageReplacementAsync(Guid previousId,DispatchOffer offer,DateTimeOffset now,CancellationToken ct)
    {
        await RequireTripLockAsync(offer.TripId,ct);
        var previous=await db.Set<DispatchOffer>().SingleOrDefaultAsync(x=>x.Id==previousId &&
            x.TripId==offer.TripId && x.CaptainId==offer.CaptainId,ct)??throw AppFault.Missing();
        // The captain must be able to take the new offer at once: the old one ends here.
        if(!offer.IsAvailableTo(offer.CaptainId,now)||offer.Version!=1||offer.PickupCalculatedAt is null||
            !previous.IsAvailableTo(offer.CaptainId,now)||previous.ExpiresAt<offer.ExpiresAt||
            previous.DutyVersion>=offer.DutyVersion||previous.VehicleId!=offer.VehicleId||
            previous.CategoryVersion!=offer.CategoryVersion||
            !previous.MatchesTrip(offer.TripId,offer.RiderId,offer.TripVersion,offer.CategoryId,offer.Passengers,offer.Pickup)||
            await db.Set<DispatchOffer>().AnyAsync(x=>x.TripId==offer.TripId&&x.TripVersion==offer.TripVersion&&
                (x.State==DispatchOfferState.Accepted||(x.Id!=previousId&&x.CaptainId==offer.CaptainId&&x.State==DispatchOfferState.Pending)),ct))
            throw new AppFault(409,"state_conflict","لا يمكن تجديد العرض");
        // Flush only this supersession before inserting the new row, because
        // PostgreSQL's partial unique index forbids two pending offers. The
        // caller still owns the transaction; rollback undoes both writes.
        if(db.ChangeTracker.HasChanges())throw new InvalidOperationException("Replacement requires a clean staged context.");
        previous.Supersede(previous.Version,now);
        await db.SaveChangesAsync(ct);
        db.Add(offer);
    }

    public Task<DispatchOffer?> ReadOwnedAsync(Guid captainId, Guid offerId, CancellationToken ct) =>
        db.Set<DispatchOffer>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == offerId && x.CaptainId == captainId, ct);

    public async Task<DispatchOffer?> LoadOwnedForUpdateAsync(Guid tripId, Guid captainId, Guid offerId, CancellationToken ct)
    {
        await RequireTripLockAsync(tripId, ct);
        return await db.Set<DispatchOffer>().SingleOrDefaultAsync(
            x => x.TripId == tripId && x.Id == offerId && x.CaptainId == captainId, ct);
    }

    public async Task<IReadOnlyList<DispatchOffer>> LoadPendingCompetitorsAsync(Guid tripId, Guid acceptedOfferId, CancellationToken ct)
    {
        await RequireTripLockAsync(tripId, ct);
        return await db.Set<DispatchOffer>().Where(x => x.TripId == tripId && x.Id != acceptedOfferId &&
            x.State == DispatchOfferState.Pending).OrderBy(x => x.Id).ToListAsync(ct);
    }

    private async Task RequireTripLockAsync(Guid tripId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not { } transaction ||
            transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Dispatch requires caller-owned READ COMMITTED.");
        var key = TripTransaction.LockKey(tripId);
        var held = await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM pg_locks
                WHERE locktype = 'advisory' AND pid = pg_backend_pid()
                  AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                  AND granted AND mode = 'ExclusiveLock' AND objsubid = 1
                  AND classid::bigint = ((hashtextextended({key}, 0) >> 32) & 4294967295)
                  AND objid::bigint = (hashtextextended({key}, 0) & 4294967295)
            ) AS "Value"
            """).SingleAsync(ct);
        if (!held) throw new InvalidOperationException("Caller must acquire the trip lock before dispatch.");
        if (db.ChangeTracker.Entries<DispatchOffer>().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Load all offer evidence before staging offer mutations.");
        // A fresh read after acquiring the lock must not return a previously tracked snapshot.
        foreach (var entry in db.ChangeTracker.Entries<DispatchOffer>().ToArray())
            await entry.ReloadAsync(ct);
    }
}
