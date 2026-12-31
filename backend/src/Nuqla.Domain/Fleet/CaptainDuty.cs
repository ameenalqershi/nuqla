namespace Nuqla.Domain.Fleet;

public enum DutyState { Offline, Online, Break, Busy }
public enum BreakResume { Manual, Automatic }

public sealed record HomeDestination
{
    public double Latitude { get; }
    public double Longitude { get; }
    public DateTimeOffset Until { get; }

    public HomeDestination(double latitude, double longitude, DateTimeOffset until)
    {
        if (!double.IsFinite(latitude) || latitude is < -90 or > 90)
            throw new ArgumentOutOfRangeException(nameof(latitude));
        if (!double.IsFinite(longitude) || longitude is < -180 or > 180)
            throw new ArgumentOutOfRangeException(nameof(longitude));
        Latitude = latitude;
        Longitude = longitude;
        Until = until;
    }
}

public sealed record DutySnapshot(
    DutyState State, long Version, DateTimeOffset? LastHeartbeat,
    DateTimeOffset? BreakUntil, BreakResume? ResumeMode,
    HomeDestination? Homeward, Guid? AssignedTrip, Guid? VehicleId)
{
    private readonly long? changed;
    /// <summary>The version of the last change other than presence. A captain who only moves is
    /// still the captain an offer was made to, so offers are bound to this and not to Version.</summary>
    public long ChangedVersion { get => changed ?? Version; init => changed = value; }
}

/// <summary>
/// Domain command boundary. Approval and vehicle are authoritative server-side
/// inputs. Persist state with an atomic version check and unique active trip
/// assignment; the process-local lock is not distributed concurrency control.
/// </summary>
public sealed class CaptainDuty
{
    private readonly object gate = new();
    private DutySnapshot state = new(DutyState.Offline, 1, null, null, null, null, null, null);
    public Guid CaptainId { get; }
    public DutySnapshot Snapshot { get { lock (gate) return state; } }

    public CaptainDuty(Guid captainId)
    {
        if (captainId == Guid.Empty) throw new ArgumentException("Captain identity is required.", nameof(captainId));
        CaptainId = captainId;
    }

    /// <summary>Reconstitute persisted state, rejecting impossible combinations.</summary>
    public static CaptainDuty Restore(Guid captainId, DutySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var offline = snapshot.State == DutyState.Offline;
        var busy = snapshot.State == DutyState.Busy;
        var onBreak = snapshot.State == DutyState.Break;
        if (!Enum.IsDefined(snapshot.State) || snapshot.Version < 1 ||
            snapshot.ChangedVersion < 1 || snapshot.ChangedVersion > snapshot.Version ||
            offline != (snapshot.VehicleId is null) || snapshot.VehicleId == Guid.Empty ||
            offline != (snapshot.LastHeartbeat is null) ||
            busy != (snapshot.AssignedTrip is not null) || snapshot.AssignedTrip == Guid.Empty ||
            onBreak != (snapshot.BreakUntil is not null) ||
            onBreak != (snapshot.ResumeMode is not null) ||
            (snapshot.ResumeMode is { } mode && !Enum.IsDefined(mode)) ||
            (snapshot.Homeward is not null && snapshot.State != DutyState.Online))
            throw new ArgumentException("Invalid persisted duty state.", nameof(snapshot));
        return new CaptainDuty(captainId) { state = snapshot };
    }

    public void GoOnline(long expectedVersion, bool captainApproved, FleetVehicle vehicle, DateTimeOffset now)
    {
        lock (gate)
        {
            RequireVersion(expectedVersion);
            RequireNotBusy();
            if (!Approved(captainApproved, vehicle)) throw new InvalidOperationException("Approved captain and owned approved vehicle required.");
            RequireForward(now);
            Set(state with { State = DutyState.Online, LastHeartbeat = now, BreakUntil = null, ResumeMode = null, Homeward = null, VehicleId = vehicle.Id });
        }
    }

    public void GoOffline(long expectedVersion)
    {
        lock (gate)
        {
            RequireVersion(expectedVersion);
            RequireNotBusy();
            Set(state with { State = DutyState.Offline, LastHeartbeat = null, BreakUntil = null, ResumeMode = null, Homeward = null, VehicleId = null });
        }
    }

    public void Heartbeat(long expectedVersion, DateTimeOffset now)
    {
        lock (gate)
        {
            RequireVersion(expectedVersion);
            if (state.State == DutyState.Offline) throw new InvalidOperationException("Offline captain cannot publish availability heartbeat.");
            RequireForward(now);
            Set(state with { LastHeartbeat = now }, presenceOnly: true);
        }
    }

    public void StartBreak(long expectedVersion, DateTimeOffset now, DateTimeOffset until, BreakResume resume)
    {
        lock (gate)
        {
            RequireVersion(expectedVersion);
            if (state.State != DutyState.Online) throw new InvalidOperationException("Only online idle captains can start a break.");
            if (until <= now) throw new ArgumentOutOfRangeException(nameof(until));
            if (!Enum.IsDefined(resume)) throw new ArgumentOutOfRangeException(nameof(resume));
            Set(state with { State = DutyState.Break, BreakUntil = until, ResumeMode = resume, Homeward = null });
        }
    }

    public bool TryAutoResume(long expectedVersion, bool captainApproved, FleetVehicle vehicle, DateTimeOffset now, TimeSpan presenceLimit)
    {
        lock (gate)
        {
            RequireVersion(expectedVersion);
            ValidatePresenceLimit(presenceLimit);
            if (state.State != DutyState.Break || state.ResumeMode != BreakResume.Automatic ||
                state.BreakUntil is not { } until || now < until ||
                !Approved(captainApproved, vehicle) || state.VehicleId != vehicle.Id || !Fresh(now, presenceLimit)) return false;
            Set(state with { State = DutyState.Online, BreakUntil = null, ResumeMode = null });
            return true;
        }
    }

    public void SetHomeward(long expectedVersion, HomeDestination? destination, DateTimeOffset now)
    {
        lock (gate)
        {
            RequireVersion(expectedVersion);
            if (state.State != DutyState.Online) throw new InvalidOperationException("Homeward mode requires online idle state.");
            if (destination is not null && destination.Until <= now)
                throw new ArgumentOutOfRangeException(nameof(destination));
            Set(state with { Homeward = destination });
        }
    }

    public HomeDestination? ActiveHomeward(DateTimeOffset now)
    {
        lock (gate) return state.State == DutyState.Online && state.Homeward is { } home && home.Until > now ? home : null;
    }

    public bool CanAccept(bool captainApproved, FleetVehicle vehicle, Guid categoryId, int passengers, DateTimeOffset now, TimeSpan presenceLimit)
    {
        lock (gate)
        {
            ValidatePresenceLimit(presenceLimit);
            return Eligible(captainApproved, vehicle, categoryId, passengers, now, presenceLimit);
        }
    }

    public void Assign(long expectedVersion, Guid tripId, bool captainApproved, FleetVehicle vehicle,
        Guid categoryId, int passengers, DateTimeOffset now, TimeSpan presenceLimit)
    {
        lock (gate)
        {
            RequireVersion(expectedVersion);
            ValidatePresenceLimit(presenceLimit);
            if (tripId == Guid.Empty) throw new ArgumentException("Trip identity is required.", nameof(tripId));
            if (!Eligible(captainApproved, vehicle, categoryId, passengers, now, presenceLimit))
                throw new InvalidOperationException("Captain is not eligible for assignment.");
            Set(state with { State = DutyState.Busy, AssignedTrip = tripId, Homeward = null });
        }
    }

    public void CompleteAssignment(long expectedVersion, Guid tripId, bool captainApproved, FleetVehicle? vehicle,
        DateTimeOffset now, TimeSpan presenceLimit)
    {
        lock (gate)
        {
            RequireVersion(expectedVersion);
            ValidatePresenceLimit(presenceLimit);
            if (tripId == Guid.Empty || state.State != DutyState.Busy || state.AssignedTrip != tripId)
                throw new InvalidOperationException("Only the current trip can release the assignment.");
            var online = vehicle is not null && Approved(captainApproved, vehicle) && state.VehicleId == vehicle.Id && Fresh(now, presenceLimit);
            Set(state with { State = online ? DutyState.Online : DutyState.Offline,
                AssignedTrip = null, LastHeartbeat = online ? state.LastHeartbeat : null, VehicleId = online ? state.VehicleId : null });
        }
    }

    private bool Approved(bool captainApproved, FleetVehicle vehicle) =>
        captainApproved && vehicle.CaptainId == CaptainId && vehicle.Approval == VehicleApproval.Approved;
    private bool Eligible(bool captainApproved, FleetVehicle vehicle, Guid categoryId, int passengers, DateTimeOffset now, TimeSpan limit) =>
        state.State == DutyState.Online && state.AssignedTrip is null && captainApproved &&
        state.VehicleId == vehicle.Id && vehicle.IsEligible(CaptainId, categoryId, passengers) && Fresh(now, limit);
    private bool Fresh(DateTimeOffset now, TimeSpan limit) =>
        state.LastHeartbeat is { } last && last <= now && now - last < limit;
    private static void ValidatePresenceLimit(TimeSpan limit)
    {
        if (limit <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(limit));
    }
    private void RequireNotBusy()
    {
        if (state.State == DutyState.Busy || state.AssignedTrip is not null)
            throw new InvalidOperationException("Cannot change duty while assigned.");
    }
    private void RequireForward(DateTimeOffset now)
    {
        if (state.LastHeartbeat is { } last && now < last)
            throw new InvalidOperationException("Heartbeat cannot move backwards.");
    }
    private void RequireVersion(long expected)
    {
        if (expected != state.Version) throw new InvalidOperationException("Stale duty version.");
    }
    private void Set(DutySnapshot next, bool presenceOnly = false)
    {
        var version = checked(state.Version + 1);
        state = next with { Version = version, ChangedVersion = presenceOnly ? state.ChangedVersion : version };
    }
}
