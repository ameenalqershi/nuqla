using Nuqla.Domain.Fleet;

namespace Nuqla.UnitTests.Fleet;

/// <summary>Every duty state against every duty command. A captain receives trips
/// only from here, so a wrong move would offer trips to someone on a break, offline
/// or already driving. After every accepted move the stored state must still restore.</summary>
public sealed class CaptainDutyStateMachineTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 18, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Presence = TimeSpan.FromMinutes(2);

    public enum Stage { Offline, Online, Homeward, ManualBreak, AutomaticBreak, Busy }
    public enum Command { GoOnline, GoOffline, Heartbeat, StartBreak, SetHomeward, Assign, CompleteAssignment, AutoResume }

    private static readonly Dictionary<Stage, (Command Command, DutyState Lands)[]> Allowed = new()
    {
        [Stage.Offline] = [(Command.GoOnline, DutyState.Online), (Command.GoOffline, DutyState.Offline)],
        [Stage.Online] = [(Command.GoOnline, DutyState.Online), (Command.GoOffline, DutyState.Offline),
            (Command.Heartbeat, DutyState.Online), (Command.StartBreak, DutyState.Break),
            (Command.SetHomeward, DutyState.Online), (Command.Assign, DutyState.Busy)],
        [Stage.Homeward] = [(Command.GoOnline, DutyState.Online), (Command.GoOffline, DutyState.Offline),
            (Command.Heartbeat, DutyState.Online), (Command.StartBreak, DutyState.Break),
            (Command.SetHomeward, DutyState.Online), (Command.Assign, DutyState.Busy)],
        [Stage.ManualBreak] = [(Command.GoOnline, DutyState.Online), (Command.GoOffline, DutyState.Offline),
            (Command.Heartbeat, DutyState.Break)],
        [Stage.AutomaticBreak] = [(Command.GoOnline, DutyState.Online), (Command.GoOffline, DutyState.Offline),
            (Command.Heartbeat, DutyState.Break), (Command.AutoResume, DutyState.Online)],
        [Stage.Busy] = [(Command.Heartbeat, DutyState.Busy), (Command.CompleteAssignment, DutyState.Online)],
    };

    public static TheoryData<Stage, Command> Every()
    {
        var data = new TheoryData<Stage, Command>();
        foreach (var stage in Enum.GetValues<Stage>())
            foreach (var command in Enum.GetValues<Command>()) data.Add(stage, command);
        return data;
    }

    public static TheoryData<Stage, Command> Permitted()
    {
        var data = new TheoryData<Stage, Command>();
        foreach (var (stage, moves) in Allowed)
            foreach (var (command, _) in moves) data.Add(stage, command);
        return data;
    }

    [Theory]
    [MemberData(nameof(Every))]
    public void Only_listed_moves_succeed_and_refused_moves_change_nothing(Stage stage, Command command)
    {
        var shift = new Shift().To(stage);
        var before = shift.Duty.Snapshot;
        var move = Allowed[stage].FirstOrDefault(m => m.Command == command);
        if (move != default)
        {
            Assert.True(shift.Run(command));
            var after = shift.Duty.Snapshot;
            Assert.Equal(move.Lands, after.State);
            Assert.Equal(before.Version + 1, after.Version);
            // What is stored can always be read back: no half-made state.
            Assert.Equal(after, CaptainDuty.Restore(shift.Duty.CaptainId, after).Snapshot);
        }
        else
        {
            var refused = false;
            try { refused = !shift.Run(command); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException) { refused = true; }
            Assert.True(refused, $"{command} must be refused while {stage}");
            Assert.Equal(before, shift.Duty.Snapshot);
        }
    }

    [Theory]
    [MemberData(nameof(Permitted))]
    public void A_stale_version_is_refused_for_every_permitted_move(Stage stage, Command command)
    {
        var shift = new Shift().To(stage);
        var before = shift.Duty.Snapshot;
        Assert.Throws<InvalidOperationException>(() => shift.Run(command, versionOffset: -1));
        Assert.Equal(before, shift.Duty.Snapshot);
    }

    [Theory]
    [InlineData(Stage.Online)]
    [InlineData(Stage.Homeward)]
    public void Only_a_fresh_idle_captain_with_a_fitting_vehicle_is_offered_trips(Stage stage)
    {
        var shift = new Shift().To(stage);
        Assert.True(shift.Duty.CanAccept(true, shift.Vehicle, shift.Category, 4, shift.Now, Presence));
        Assert.False(shift.Duty.CanAccept(false, shift.Vehicle, shift.Category, 4, shift.Now, Presence));
        Assert.False(shift.Duty.CanAccept(true, shift.Vehicle, Guid.NewGuid(), 4, shift.Now, Presence));
        Assert.False(shift.Duty.CanAccept(true, shift.Vehicle, shift.Category, 5, shift.Now, Presence));
        Assert.False(shift.Duty.CanAccept(true, shift.Vehicle, shift.Category, 4, shift.Now.Add(Presence), Presence),
            "a captain whose phone stopped reporting is not offered trips");
        Assert.False(shift.Duty.CanAccept(true, new FleetVehicle(shift.Vehicle.Id, shift.Duty.CaptainId,
            shift.Category, 4, VehicleApproval.Disabled), shift.Category, 4, shift.Now, Presence));
    }

    [Theory]
    [InlineData(Stage.Offline)]
    [InlineData(Stage.ManualBreak)]
    [InlineData(Stage.AutomaticBreak)]
    [InlineData(Stage.Busy)]
    public void Nobody_offline_on_a_break_or_driving_is_offered_trips(Stage stage)
    {
        var shift = new Shift().To(stage);
        Assert.False(shift.Duty.CanAccept(true, shift.Vehicle, shift.Category, 1, shift.Now, Presence));
    }

    [Fact]
    public void After_the_trip_a_silent_phone_takes_the_captain_offline_not_back_online()
    {
        var shift = new Shift().To(Stage.Busy);
        shift.Now = shift.Now.Add(Presence).AddSeconds(1);
        shift.Run(Command.CompleteAssignment);
        var after = shift.Duty.Snapshot;
        Assert.Equal(DutyState.Offline, after.State);
        Assert.Null(after.VehicleId);
        Assert.Null(after.AssignedTrip);
        Assert.Equal(after, CaptainDuty.Restore(shift.Duty.CaptainId, after).Snapshot);
    }

    [Fact]
    public void A_vehicle_disabled_during_the_trip_takes_the_captain_offline_afterwards()
    {
        var shift = new Shift().To(Stage.Busy);
        shift.Vehicle = new FleetVehicle(shift.Vehicle.Id, shift.Duty.CaptainId, shift.Category, 4, VehicleApproval.Disabled);
        shift.Run(Command.CompleteAssignment);
        Assert.Equal(DutyState.Offline, shift.Duty.Snapshot.State);
    }

    [Fact]
    public void Only_the_current_trip_releases_the_captain()
    {
        var shift = new Shift().To(Stage.Busy);
        var before = shift.Duty.Snapshot;
        Assert.Throws<InvalidOperationException>(() => shift.Duty.CompleteAssignment(before.Version, Guid.NewGuid(),
            true, shift.Vehicle, shift.Now, Presence));
        Assert.Equal(before, shift.Duty.Snapshot);
    }

    [Fact]
    public void Automatic_break_resumes_only_when_it_ends_and_the_phone_still_reports()
    {
        var shift = new Shift().To(Stage.AutomaticBreak);
        var version = shift.Duty.Snapshot.Version;
        Assert.False(shift.Duty.TryAutoResume(version, true, shift.Vehicle, shift.BreakEnds.AddSeconds(-1), Presence));
        Assert.False(shift.Duty.TryAutoResume(version, true, shift.Vehicle, shift.BreakEnds.Add(Presence), Presence),
            "no heartbeat since the break began");
        shift.Duty.Heartbeat(version, shift.BreakEnds);
        Assert.False(shift.Duty.TryAutoResume(version + 1, false, shift.Vehicle, shift.BreakEnds, Presence));
        Assert.True(shift.Duty.TryAutoResume(version + 1, true, shift.Vehicle, shift.BreakEnds, Presence));
        Assert.Equal(DutyState.Online, shift.Duty.Snapshot.State);
    }

    [Fact]
    public void Homeward_mode_ends_with_its_deadline_and_with_any_trip_or_break()
    {
        var shift = new Shift().To(Stage.Homeward);
        var until = shift.Duty.Snapshot.Homeward!.Until;
        Assert.NotNull(shift.Duty.ActiveHomeward(until.AddSeconds(-1)));
        Assert.Null(shift.Duty.ActiveHomeward(until));
        shift.Run(Command.Assign);
        Assert.Null(shift.Duty.Snapshot.Homeward);
        var other = new Shift().To(Stage.Homeward);
        other.Run(Command.StartBreak);
        Assert.Null(other.Duty.Snapshot.Homeward);
    }

    [Fact]
    public void Heartbeats_cannot_go_back_in_time()
    {
        var shift = new Shift().To(Stage.Online);
        var before = shift.Duty.Snapshot;
        Assert.Throws<InvalidOperationException>(() => shift.Duty.Heartbeat(before.Version, before.LastHeartbeat!.Value.AddSeconds(-1)));
        Assert.Equal(before, shift.Duty.Snapshot);
    }

    [Fact]
    public void Impossible_stored_states_are_refused_on_restore()
    {
        var captain = Guid.NewGuid();
        var vehicle = Guid.NewGuid();
        DutySnapshot[] impossible =
        [
            new(DutyState.Offline, 1, null, null, null, null, null, vehicle),
            new(DutyState.Online, 1, null, null, null, null, null, vehicle),
            new(DutyState.Busy, 2, Start, null, null, null, null, vehicle),
            new(DutyState.Online, 2, Start, null, null, null, Guid.NewGuid(), vehicle),
            new(DutyState.Break, 2, Start, null, BreakResume.Manual, null, null, vehicle),
            new(DutyState.Busy, 2, Start, null, null, new HomeDestination(15, 44, Start.AddHours(1)), Guid.NewGuid(), vehicle),
            new(DutyState.Online, 0, Start, null, null, null, null, vehicle),
        ];
        foreach (var snapshot in impossible)
            Assert.Throws<ArgumentException>(() => CaptainDuty.Restore(captain, snapshot));
    }

    /// <summary>Drives one captain's duty through the real domain commands only.</summary>
    private sealed class Shift
    {
        public CaptainDuty Duty { get; } = new(Guid.NewGuid());
        public Guid Category { get; } = Guid.NewGuid();
        public FleetVehicle Vehicle { get; set; }
        public DateTimeOffset Now { get; set; } = Start;
        public DateTimeOffset BreakEnds => Start.AddMinutes(30);

        public Shift() => Vehicle = new FleetVehicle(Guid.NewGuid(), Duty.CaptainId, Category, 4, VehicleApproval.Approved);

        public Shift To(Stage stage)
        {
            if (stage == Stage.Offline) return this;
            Duty.GoOnline(Duty.Snapshot.Version, true, Vehicle, Now);
            switch (stage)
            {
                case Stage.Homeward: Duty.SetHomeward(Duty.Snapshot.Version, new HomeDestination(15.3, 44.2, Now.AddHours(1)), Now); break;
                case Stage.ManualBreak: Duty.StartBreak(Duty.Snapshot.Version, Now, BreakEnds, BreakResume.Manual); break;
                case Stage.AutomaticBreak: Duty.StartBreak(Duty.Snapshot.Version, Now, BreakEnds, BreakResume.Automatic); break;
                case Stage.Busy: Run(Command.Assign); break;
            }
            return this;
        }

        /// <summary>Runs one command. Returns false only for the one command that
        /// reports a refusal instead of throwing (automatic resume).</summary>
        public bool Run(Command command, int versionOffset = 0)
        {
            var version = Duty.Snapshot.Version + versionOffset;
            switch (command)
            {
                case Command.GoOnline: Duty.GoOnline(version, true, Vehicle, Now); return true;
                case Command.GoOffline: Duty.GoOffline(version); return true;
                case Command.Heartbeat: Duty.Heartbeat(version, Now); return true;
                case Command.StartBreak: Duty.StartBreak(version, Now, BreakEnds, BreakResume.Manual); return true;
                case Command.SetHomeward: Duty.SetHomeward(version, new HomeDestination(15.4, 44.1, Now.AddHours(2)), Now); return true;
                case Command.Assign: Duty.Assign(version, Guid.NewGuid(), true, Vehicle, Category, 4, Now, Presence); return true;
                case Command.CompleteAssignment:
                    Duty.CompleteAssignment(version, Duty.Snapshot.AssignedTrip ?? Guid.NewGuid(), true, Vehicle, Now, Presence);
                    return true;
                case Command.AutoResume:
                    // At the end of the break, with a presence window wide enough that only the state decides.
                    return Duty.TryAutoResume(version, true, Vehicle, BreakEnds, TimeSpan.FromHours(1));
                default: throw new ArgumentOutOfRangeException(nameof(command));
            }
        }
    }
}
