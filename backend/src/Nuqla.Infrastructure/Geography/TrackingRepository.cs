using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;
using Nuqla.Application.Geography;
using Nuqla.Domain.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Geography;

public sealed class TrackingRepository(NuqlaDbContext db) : ITrackingRepository
{
    public async Task<LocationObservation?> GetLatestAsync(Guid captainId, CancellationToken ct)
    {
        var row = await db.Set<CaptainLocationRow>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaptainId == captainId, ct);
        return row?.ToDomain();
    }

    public async Task RequireWriteTransactionAsync(Guid captainId, CancellationToken ct)
    {
        if (captainId == Guid.Empty || db.Database.CurrentTransaction is not { } transaction ||
            transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Tracking writes require a caller-owned READ COMMITTED transaction.");

        var key = TrackingTransaction.LockKey(captainId);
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
        if (!held) throw new InvalidOperationException("The captain location lock must already be held.");
    }

    public async Task StoreLatestAsync(Guid captainId, LocationObservation observation, CancellationToken ct)
    {
        await RequireWriteTransactionAsync(captainId, ct);
        var set = db.Set<CaptainLocationRow>();
        var local = set.Local.SingleOrDefault(x => x.CaptainId == captainId);
        if (local is not null)
        {
            var entry = db.Entry(local);
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Only one location observation may be staged per captain per transaction.");
            await entry.ReloadAsync(ct);
        }
        var row = await set.SingleOrDefaultAsync(x => x.CaptainId == captainId, ct);
        if (row is null)
        {
            row = new CaptainLocationRow { CaptainId = captainId };
            db.Add(row);
        }
        else if (observation.Sequence <= row.Sequence || observation.RecordedAt < row.RecordedAt)
            throw new DbUpdateConcurrencyException("Location observation regressed.");
        row.Apply(observation);
    }
}

internal sealed class CaptainLocationRow
{
    public Guid CaptainId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public double AccuracyMeters { get; set; }
    public long Sequence { get; set; }
    public double? HeadingDegrees { get; set; }
    public double? SpeedMetersPerSecond { get; set; }

    public LocationObservation ToDomain() => new(new(Latitude, Longitude), RecordedAt,
        AccuracyMeters, Sequence, HeadingDegrees, SpeedMetersPerSecond);
    public void Apply(LocationObservation value)
    {
        Latitude = value.Point.Latitude;
        Longitude = value.Point.Longitude;
        RecordedAt = value.RecordedAt;
        AccuracyMeters = value.AccuracyMeters;
        Sequence = value.Sequence;
        HeadingDegrees = value.HeadingDegrees;
        SpeedMetersPerSecond = value.SpeedMetersPerSecond;
    }
}
