using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Domain.Fleet;

namespace Nuqla.Infrastructure.Fleet;

/// <summary>Uses the existing scoped EF unit of work once the fleet mapping is
/// registered. The version concurrency token protects independent DbContexts.</summary>
public sealed class EfFleetDutyStore(DbContext db) : IFleetDutyStore
{
    public async Task<IReadOnlyList<Guid>> OnlineCaptainIdsAsync(Guid categoryId, Guid? after, int take, CancellationToken ct) =>
        await (from duty in db.Set<FleetDutyRecord>().AsNoTracking()
               join vehicle in db.Set<RegisteredVehicle>().AsNoTracking() on duty.VehicleId equals (Guid?)vehicle.Id
               where duty.State == DutyState.Online && duty.AssignedTrip == null &&
                   duty.CaptainId == vehicle.CaptainId && vehicle.CategoryId == categoryId &&
                   vehicle.Approval == VehicleApproval.Approved &&
                   (after == null || duty.CaptainId.CompareTo(after.Value) > 0)
               orderby duty.CaptainId
               select duty.CaptainId).Take(take).ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> DueAutomaticBreakIdsAsync(DateTimeOffset now, Guid? after, int take, CancellationToken ct) =>
        await db.Set<FleetDutyRecord>().AsNoTracking()
            .Where(d => d.State == DutyState.Break && d.ResumeMode == BreakResume.Automatic &&
                d.BreakUntil <= now && (after == null || d.CaptainId.CompareTo(after.Value) > 0))
            .OrderBy(d => d.CaptainId).Select(d => d.CaptainId).Take(take).ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> ExpiredHomewardIdsAsync(DateTimeOffset now, Guid? after, int take, CancellationToken ct) =>
        await db.Set<FleetDutyRecord>().AsNoTracking()
            .Where(d => d.State == DutyState.Online && d.HomeUntil != null &&
                d.HomeUntil <= now && (after == null || d.CaptainId.CompareTo(after.Value) > 0))
            .OrderBy(d => d.CaptainId).Select(d => d.CaptainId).Take(take).ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> IdleDutyIdsAsync(Guid? after, int take, CancellationToken ct) =>
        await db.Set<FleetDutyRecord>().AsNoTracking()
            .Where(d => (d.State == DutyState.Online || d.State == DutyState.Break) &&
                (after == null || d.CaptainId.CompareTo(after.Value) > 0))
            .OrderBy(d => d.CaptainId).Select(d => d.CaptainId).Take(take).ToListAsync(ct);

    public async Task<CaptainDuty> ReadAsync(Guid captainId, CancellationToken ct)
    {
        var record = await db.Set<FleetDutyRecord>().AsNoTracking().SingleOrDefaultAsync(x => x.CaptainId == captainId, ct);
        return record?.Restore() ?? new CaptainDuty(captainId);
    }

    public async Task RequireDispatchTransactionAsync(CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not { } transaction ||
            transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Fleet participant requires a caller-owned READ COMMITTED transaction.");

        // PostgreSQL represents the bigint advisory-lock key as high/low 32-bit
        // OIDs. Inspect rather than acquire: never silently take locks out of order.
        var held = await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM pg_locks
                WHERE locktype = 'advisory' AND pid = pg_backend_pid()
                  AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                  AND granted AND mode = 'ExclusiveLock' AND objsubid = 1
                  AND classid::bigint = ((hashtextextended({FleetTransaction.LockKey}, 0) >> 32) & 4294967295)
                  AND objid::bigint = (hashtextextended({FleetTransaction.LockKey}, 0) & 4294967295)
            ) AS "Value"
            """).SingleAsync(ct);
        if (!held) throw new InvalidOperationException("Fleet eligibility lock must already be held by the caller.");
    }

    public async Task<CaptainDuty> LoadAsync(Guid captainId, CancellationToken ct)
    {
        var record = await db.Set<FleetDutyRecord>().SingleOrDefaultAsync(x => x.CaptainId == captainId, ct);
        return record?.Restore() ?? new CaptainDuty(captainId);
    }

    public async Task StageAsync(CaptainDuty duty, long expectedVersion, CancellationToken ct)
    {
        var snapshot = duty.Snapshot;
        if (expectedVersion < 1 || snapshot.Version != checked(expectedVersion + 1))
            throw AppFault.Version();
        var records = db.Set<FleetDutyRecord>();
        var row = await records.FindAsync([duty.CaptainId], ct);
        if (row is null)
        {
            if (expectedVersion != 1) throw AppFault.Version();
            records.Add(new FleetDutyRecord(duty));
        }
        else
        {
            if (row.Version != expectedVersion) throw AppFault.Version();
            row.Apply(snapshot);
        }
    }
}
