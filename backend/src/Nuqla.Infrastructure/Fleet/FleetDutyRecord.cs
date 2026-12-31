using Nuqla.Domain.Fleet;

namespace Nuqla.Infrastructure.Fleet;

public sealed class FleetDutyRecord
{
    private FleetDutyRecord() { }
    public FleetDutyRecord(CaptainDuty duty)
    {
        CaptainId = duty.CaptainId;
        Apply(duty.Snapshot);
    }
    public Guid CaptainId { get; private set; }
    public DutyState State { get; private set; }
    public long Version { get; private set; }
    public long ChangedVersion { get; private set; }
    public DateTimeOffset? LastHeartbeat { get; private set; }
    public DateTimeOffset? BreakUntil { get; private set; }
    public BreakResume? ResumeMode { get; private set; }
    public double? HomeLatitude { get; private set; }
    public double? HomeLongitude { get; private set; }
    public DateTimeOffset? HomeUntil { get; private set; }
    public Guid? AssignedTrip { get; private set; }
    public Guid? VehicleId { get; private set; }

    public CaptainDuty Restore()
    {
        HomeDestination? home = null;
        if (HomeLatitude is not null || HomeLongitude is not null || HomeUntil is not null)
        {
            if (HomeLatitude is not { } latitude || HomeLongitude is not { } longitude || HomeUntil is not { } until)
                throw new InvalidOperationException("Incomplete stored homeward destination.");
            home = new HomeDestination(latitude, longitude, until);
        }
        return CaptainDuty.Restore(CaptainId, new DutySnapshot(State, Version, LastHeartbeat,
            BreakUntil, ResumeMode, home, AssignedTrip, VehicleId) { ChangedVersion = ChangedVersion });
    }

    public void Apply(DutySnapshot snapshot)
    {
        State = snapshot.State; Version = snapshot.Version; ChangedVersion = snapshot.ChangedVersion;
        LastHeartbeat = snapshot.LastHeartbeat?.ToUniversalTime();
        BreakUntil = snapshot.BreakUntil?.ToUniversalTime();
        ResumeMode = snapshot.ResumeMode;
        HomeLatitude = snapshot.Homeward?.Latitude; HomeLongitude = snapshot.Homeward?.Longitude;
        HomeUntil = snapshot.Homeward?.Until.ToUniversalTime();
        AssignedTrip = snapshot.AssignedTrip; VehicleId = snapshot.VehicleId;
    }
}
