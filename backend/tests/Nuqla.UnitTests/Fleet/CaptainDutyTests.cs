using Nuqla.Domain.Fleet;

namespace Nuqla.UnitTests.Fleet;

public sealed class CaptainDutyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 3, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);
    private readonly Guid captain = Guid.NewGuid();
    private readonly Guid category = Guid.NewGuid();
    private readonly Guid vehicleId = Guid.NewGuid();
    private FleetVehicle Vehicle(VehicleApproval approval = VehicleApproval.Approved, Guid? owner = null, Guid? kind = null, int seats = 4, Guid? id = null)
        => new(id ?? vehicleId, owner ?? captain, kind ?? category, seats, approval);
    private CaptainDuty Online()
    {
        var duty = new CaptainDuty(captain);
        duty.GoOnline(1, true, Vehicle(), Now);
        return duty;
    }

    [Theory]
    [InlineData(VehicleApproval.Pending)]
    [InlineData(VehicleApproval.Rejected)]
    [InlineData(VehicleApproval.Disabled)]
    public void UnapprovedVehicleCannotGoOnline(VehicleApproval approval)
    {
        var duty = new CaptainDuty(captain);
        Assert.Throws<InvalidOperationException>(() => duty.GoOnline(1, true, Vehicle(approval), Now));
        Assert.Equal(DutyState.Offline, duty.Snapshot.State);
        Assert.Equal(1, duty.Snapshot.Version);
    }

    [Fact]
    public void UnapprovedCaptainAndForeignVehicleCannotGoOnline()
    {
        var duty = new CaptainDuty(captain);
        Assert.Throws<InvalidOperationException>(() => duty.GoOnline(1, false, Vehicle(), Now));
        Assert.Throws<InvalidOperationException>(() => duty.GoOnline(1, true, Vehicle(owner: Guid.NewGuid()), Now));
        Assert.Equal(1, duty.Snapshot.Version);
    }

    [Fact]
    public void EligibilityRequiresCapacityCategoryOwnershipApprovalAndFreshPresence()
    {
        var duty = Online();
        Assert.True(duty.CanAccept(true, Vehicle(), category, 4, Now, Limit));
        Assert.False(duty.CanAccept(true, Vehicle(), category, 5, Now, Limit));
        Assert.False(duty.CanAccept(true, Vehicle(), category, 0, Now, Limit));
        Assert.False(duty.CanAccept(true, Vehicle(kind: Guid.NewGuid()), category, 1, Now, Limit));
        Assert.False(duty.CanAccept(true, Vehicle(id: Guid.NewGuid()), category, 1, Now, Limit));
        Assert.False(duty.CanAccept(true, Vehicle(owner: Guid.NewGuid()), category, 1, Now, Limit));
        Assert.False(duty.CanAccept(true, Vehicle(VehicleApproval.Disabled), category, 1, Now, Limit));
        Assert.False(duty.CanAccept(false, Vehicle(), category, 1, Now, Limit));
        Assert.False(duty.CanAccept(true, Vehicle(), category, 1, Now + Limit, Limit));
        Assert.False(duty.CanAccept(true, Vehicle(), category, 1, Now.AddSeconds(-1), Limit));
        duty.Heartbeat(2, Now + Limit);
        Assert.True(duty.CanAccept(true, Vehicle(), category, 1, Now + Limit, Limit));
    }

    [Fact]
    public void ANewPositionIsNotAChangeOfDuty()
    {
        var duty = Online();
        Assert.Equal((2L, 2L), (duty.Snapshot.Version, duty.Snapshot.ChangedVersion));
        duty.Heartbeat(2, Now.AddSeconds(5));
        duty.Heartbeat(3, Now.AddSeconds(10));
        Assert.Equal((4L, 2L), (duty.Snapshot.Version, duty.Snapshot.ChangedVersion));
        var restored = CaptainDuty.Restore(captain, duty.Snapshot);
        restored.Heartbeat(4, Now.AddSeconds(15));
        Assert.Equal((5L, 2L), (restored.Snapshot.Version, restored.Snapshot.ChangedVersion));
        restored.SetHomeward(5, null, Now.AddSeconds(15));
        Assert.Equal((6L, 6L), (restored.Snapshot.Version, restored.Snapshot.ChangedVersion));
        foreach (var wrong in new[] { 0L, 5L })
            Assert.Throws<ArgumentException>(() => CaptainDuty.Restore(captain, duty.Snapshot with { ChangedVersion = wrong }));
    }

    [Fact]
    public void GoingOnlineAgainCannotMoveTheLastActivityBack()
    {
        var duty = Online();
        var before = duty.Snapshot;
        Assert.Throws<InvalidOperationException>(() => duty.GoOnline(2, true, Vehicle(), Now.AddTicks(-1)));
        Assert.Equal(before, duty.Snapshot);
        duty.GoOnline(2, true, Vehicle(), Now);
        // Going offline ends the activity, so a new start is free.
        duty.GoOffline(3);
        duty.GoOnline(4, true, Vehicle(), Now.AddSeconds(-1));
        Assert.Equal(Now.AddSeconds(-1), duty.Snapshot.LastHeartbeat);
    }

    [Fact]
    public void StaleVersionAndBackwardsHeartbeatLeaveStateUnchanged()
    {
        var duty = Online();
        var before = duty.Snapshot;
        Assert.Throws<InvalidOperationException>(() => duty.GoOffline(1));
        Assert.Throws<InvalidOperationException>(() => duty.Heartbeat(2, Now.AddSeconds(-1)));
        Assert.Equal(before, duty.Snapshot);
    }

    [Theory]
    [InlineData(BreakResume.Manual, false)]
    [InlineData(BreakResume.Automatic, true)]
    public void BreakResumeRespectsPolicyAndTime(BreakResume mode, bool automatic)
    {
        var duty = Online();
        var until = Now.AddMinutes(1);
        duty.StartBreak(2, Now, until, mode);
        Assert.False(duty.CanAccept(true, Vehicle(), category, 1, Now, Limit));
        Assert.False(duty.TryAutoResume(3, true, Vehicle(), Now, Limit));
        Assert.Equal(automatic, duty.TryAutoResume(3, true, Vehicle(), until, Limit));
        Assert.Equal(automatic ? DutyState.Online : DutyState.Break, duty.Snapshot.State);
    }

    [Fact]
    public void AutoResumeRequiresFreshPresenceAndCurrentApproval()
    {
        var duty = Online();
        duty.StartBreak(2, Now, Now + Limit, BreakResume.Automatic);
        Assert.False(duty.TryAutoResume(3, true, Vehicle(), Now + Limit, Limit));
        duty.Heartbeat(3, Now + Limit);
        Assert.False(duty.TryAutoResume(4, false, Vehicle(), Now + Limit, Limit));
        Assert.False(duty.TryAutoResume(4, true, Vehicle(VehicleApproval.Disabled), Now + Limit, Limit));
        Assert.True(duty.TryAutoResume(4, true, Vehicle(), Now + Limit, Limit));
    }

    [Fact]
    public void HomewardExpiresAndIsClearedWhenOffline()
    {
        var duty = Online();
        var destination = new HomeDestination(15.35, 44.2, Now.AddMinutes(1));
        duty.SetHomeward(2, destination, Now);
        Assert.Equal(destination, duty.ActiveHomeward(Now));
        Assert.Null(duty.ActiveHomeward(destination.Until));
        duty.GoOffline(3);
        Assert.Null(duty.Snapshot.Homeward);
        Assert.Throws<InvalidOperationException>(() => duty.SetHomeward(4, destination, Now));
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(91, 0)]
    [InlineData(0, 181)]
    [InlineData(0, double.PositiveInfinity)]
    public void InvalidHomeCoordinatesAreRejected(double lat, double lon) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new HomeDestination(lat, lon, Now));

    [Fact]
    public void ActiveTripCannotBeReplacedOrReleasedByAnotherTrip()
    {
        var duty = Online();
        var trip = Guid.NewGuid();
        duty.Assign(2, trip, true, Vehicle(), category, 2, Now, Limit);
        var busy = duty.Snapshot;
        Assert.Equal(DutyState.Busy, busy.State);
        Assert.Throws<InvalidOperationException>(() => duty.Assign(3, Guid.NewGuid(), true, Vehicle(), category, 1, Now, Limit));
        Assert.Throws<InvalidOperationException>(() => duty.GoOffline(3));
        Assert.Throws<InvalidOperationException>(() => duty.StartBreak(3, Now, Now.AddMinutes(1), BreakResume.Manual));
        Assert.Throws<InvalidOperationException>(() => duty.CompleteAssignment(3, Guid.NewGuid(), true, Vehicle(), Now, Limit));
        Assert.Equal(busy, duty.Snapshot);
        duty.CompleteAssignment(3, trip, true, Vehicle(), Now, Limit);
        Assert.Equal(DutyState.Online, duty.Snapshot.State);
        Assert.Null(duty.Snapshot.AssignedTrip);
    }

    [Fact]
    public void CompletionWithExpiredPresenceOrRevokedApprovalGoesOffline()
    {
        foreach (var (approved, time) in new[] { (false, Now), (true, Now + Limit) })
        {
            var duty = Online();
            var trip = Guid.NewGuid();
            duty.Assign(2, trip, true, Vehicle(), category, 1, Now, Limit);
            duty.CompleteAssignment(3, trip, approved, Vehicle(), time, Limit);
            Assert.Equal(DutyState.Offline, duty.Snapshot.State);
            Assert.Null(duty.Snapshot.AssignedTrip);
            Assert.Null(duty.Snapshot.LastHeartbeat);
        }
    }

    [Fact]
    public void RestoreRejectsImpossibleStateAndPreservesVersion()
    {
        var duty = Online();
        var snapshot = duty.Snapshot;
        var restored = CaptainDuty.Restore(captain, snapshot);
        Assert.Equal(snapshot, restored.Snapshot);
        Assert.Throws<ArgumentException>(() => CaptainDuty.Restore(captain, snapshot with { Version = 0 }));
        Assert.Throws<ArgumentException>(() => CaptainDuty.Restore(captain, snapshot with { VehicleId = null }));
        Assert.Throws<ArgumentException>(() => CaptainDuty.Restore(captain, snapshot with { AssignedTrip = Guid.NewGuid() }));
        Assert.Throws<ArgumentException>(() => CaptainDuty.Restore(captain, snapshot with { State = DutyState.Busy }));
        Assert.Throws<ArgumentException>(() => CaptainDuty.Restore(captain, snapshot with { State = DutyState.Offline }));
        restored.GoOffline(2);
        Assert.Equal(3L, restored.Snapshot.Version);
        Assert.Equal(snapshot, duty.Snapshot);
    }

    [Fact]
    public async Task ConcurrentAssignmentsOnSameAggregateAllowExactlyOne()
    {
        var duty = Online();
        var attempts = Enumerable.Range(0, 32).Select(_ => Task.Run(() =>
        {
            try { duty.Assign(2, Guid.NewGuid(), true, Vehicle(), category, 1, Now, Limit); return true; }
            catch (InvalidOperationException) { return false; }
        }));
        Assert.Single(await Task.WhenAll(attempts), x => x);
        Assert.Equal(3, duty.Snapshot.Version);
        Assert.Equal(DutyState.Busy, duty.Snapshot.State);
        Assert.NotNull(duty.Snapshot.AssignedTrip);
    }
}
