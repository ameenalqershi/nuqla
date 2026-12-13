using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Domain.Fleet;

namespace Nuqla.Infrastructure.Fleet;

/// <summary>Uses the existing scoped EF unit of work once the fleet mapping is
/// registered. The version concurrency token protects independent DbContexts.</summary>
public sealed class EfFleetDutyStore(DbContext db) : IFleetDutyStore
{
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
