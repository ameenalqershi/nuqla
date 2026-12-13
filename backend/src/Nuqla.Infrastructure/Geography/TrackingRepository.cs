using Microsoft.EntityFrameworkCore;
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

    public async Task StoreLatestAsync(Guid captainId, LocationObservation observation, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Tracking writes require an actor-scoped transaction.");
        var row = await db.Set<CaptainLocationRow>().FindAsync([captainId], ct);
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
