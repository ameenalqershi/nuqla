using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Fleet;

namespace Nuqla.UnitTests.Regression.Round07;

public sealed class DutyAndOfferBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();
    private static FleetVehicle Vehicle(Guid captain) => new(G(), captain, G(), 4, VehicleApproval.Approved);
    private static DispatchOffer Offer() => new(G(), G(), G(), G(), G(), G(), 1, 1, 1, 2,
        new(15.34, 44.21), Now, Now.AddSeconds(30));

    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    [InlineData(120)]
    public void GoingOnlineAgainCannotMoveHeartbeatBackwards(int seconds)
    {
        var duty = new CaptainDuty(G());
        var car = Vehicle(duty.CaptainId);
        duty.GoOnline(1, true, car, Now);
        var before = duty.Snapshot;
        Assert.Throws<InvalidOperationException>(() => duty.GoOnline(before.Version, true, car, Now.AddSeconds(-seconds)));
        Assert.Equal(before, duty.Snapshot);
    }

    [Fact]
    public void DispatchRuleOverflowCannotMutateWeightsOrVersion()
    {
        var original = DispatchRuleValues.Initial(15, 5);
        var rules = new DispatchRuleSet(original, Now, long.MaxValue);
        Assert.Throws<OverflowException>(() => rules.Change(original with { RadiusMeters = 6000 }, Now.AddSeconds(1)));
        Assert.Equal(long.MaxValue, rules.Version);
        Assert.Equal(original, rules.Values);
        Assert.Equal(Now, rules.UpdatedAt);
    }

    [Fact]
    public void StaleDutyCommandPreservesState()
    {
        var duty = new CaptainDuty(G());
        duty.GoOnline(1, true, Vehicle(duty.CaptainId), Now);
        var before = duty.Snapshot;
        Assert.Throws<InvalidOperationException>(() => duty.GoOffline(1));
        Assert.Equal(before, duty.Snapshot);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void OfferCannotBeAcceptedAtOrAfterExpiry(int seconds)
    {
        var offer = Offer();
        Assert.Throws<InvalidOperationException>(() => offer.Accept(offer.CaptainId, 1, 2, offer.ExpiresAt.AddSeconds(seconds)));
        Assert.Equal(DispatchOfferState.Pending, offer.State);
        Assert.Equal(1L, offer.Version);
        Assert.Null(offer.AssignedTripVersion);
    }

    [Fact]
    public void ExpiredOfferCannotBeReopenedOrAccepted()
    {
        var offer = Offer();
        offer.Expire(1, offer.ExpiresAt);
        Assert.Throws<InvalidOperationException>(() => offer.Accept(offer.CaptainId, 2, 2, offer.ExpiresAt));
        Assert.Equal(DispatchOfferState.Expired, offer.State);
        Assert.Equal(2L, offer.Version);
    }

    [Fact]
    public void WrongCaptainCannotRejectOffer()
    {
        var offer = Offer();
        Assert.Throws<InvalidOperationException>(() => offer.Reject(G(), 1, Now));
        Assert.Equal(DispatchOfferState.Pending, offer.State);
    }

    [Fact]
    public void PickupMetricsCannotBeReboundAfterFirstBinding()
    {
        var offer = Offer();
        offer.BindPickupMetrics(100, 20, Now);
        Assert.Throws<InvalidOperationException>(() => offer.BindPickupMetrics(1, 1, Now));
        Assert.Equal(100L, offer.PickupDistanceMeters);
        Assert.Equal(20, offer.PickupEtaSeconds);
    }
}
