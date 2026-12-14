using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Geography;

namespace Nuqla.UnitTests.Dispatch;

public sealed class DispatchOfferTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
    private static readonly GeoCoordinate Pickup = new(15.34, 44.21);
    private static DispatchOffer Offer() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 7, 3, 11, 2, Pickup, Now, Now.AddSeconds(30));

    [Fact]
    public void Only_bound_captain_and_exact_current_trip_can_use_pending_offer()
    {
        var offer = Offer();
        Assert.True(offer.IsAvailableTo(offer.CaptainId, Now));
        Assert.False(offer.IsAvailableTo(offer.RiderId, Now));
        Assert.False(offer.IsAvailableTo(offer.CaptainId, Now.AddSeconds(-1)));
        Assert.True(offer.MatchesTrip(offer.TripId, offer.RiderId, 7, offer.CategoryId, 2, Pickup));
        Assert.False(offer.MatchesTrip(offer.TripId, offer.RiderId, 8, offer.CategoryId, 2, Pickup));
        Assert.False(offer.MatchesTrip(offer.TripId, offer.RiderId, 7, offer.CategoryId, 3, Pickup));
        Assert.False(offer.MatchesTrip(offer.TripId, offer.RiderId, 7, offer.CategoryId, 2, new(15.35, 44.21)));
        Assert.False(offer.MatchesTrip(offer.TripId, Guid.NewGuid(), 7, offer.CategoryId, 2, Pickup));
        Assert.False(offer.MatchesTrip(offer.TripId, offer.RiderId, 7, Guid.NewGuid(), 2, Pickup));
    }

    [Fact]
    public void Accept_requires_exact_owner_version_and_new_trip_revision_and_cannot_repeat()
    {
        var offer = Offer();
        Assert.Throws<InvalidOperationException>(() => offer.Accept(Guid.NewGuid(), 1, 8, Now));
        Assert.Throws<InvalidOperationException>(() => offer.Accept(offer.CaptainId, 2, 8, Now));
        Assert.Throws<ArgumentException>(() => offer.Accept(offer.CaptainId, 1, 7, Now));
        Assert.Equal(DispatchOfferState.Pending, offer.State);
        Assert.Null(offer.AssignedTripVersion);
        offer.Accept(offer.CaptainId, 1, 8, Now.AddSeconds(1));
        Assert.Equal(DispatchOfferState.Accepted, offer.State);
        Assert.Equal(2L, offer.Version);
        Assert.Equal(8L, offer.AssignedTripVersion);
        Assert.Equal(Now.AddSeconds(1), offer.ResolvedAt);
        Assert.False(offer.IsAvailableTo(offer.CaptainId, Now.AddSeconds(2)));
        Assert.Throws<InvalidOperationException>(() => offer.Accept(offer.CaptainId, 2, 9, Now.AddSeconds(2)));
        Assert.Throws<InvalidOperationException>(() => offer.Supersede(2, Now.AddSeconds(2)));
    }

    [Fact]
    public void Exact_deadline_rejects_acceptance_and_expiry_is_terminal()
    {
        var offer = Offer();
        Assert.True(offer.IsAvailableTo(offer.CaptainId, offer.ExpiresAt.AddTicks(-1)));
        Assert.Throws<InvalidOperationException>(() => offer.Expire(1, Now));
        Assert.False(offer.IsAvailableTo(offer.CaptainId, offer.ExpiresAt));
        Assert.Throws<InvalidOperationException>(() => offer.Accept(offer.CaptainId, 1, 8, offer.ExpiresAt));
        Assert.Throws<InvalidOperationException>(() => offer.Reject(offer.CaptainId, 1, offer.ExpiresAt));
        Assert.Equal(1L, offer.Version);
        offer.Expire(1, offer.ExpiresAt);
        Assert.Equal(DispatchOfferState.Expired, offer.State);
        Assert.Throws<InvalidOperationException>(() => offer.Accept(offer.CaptainId, 2, 8, Now));
    }

    [Fact]
    public void Reject_and_competing_offer_supersession_are_irreversible()
    {
        var rejected = Offer();
        Assert.Throws<InvalidOperationException>(() => rejected.Reject(rejected.RiderId, 1, Now));
        rejected.Reject(rejected.CaptainId, 1, Now);
        Assert.Equal(DispatchOfferState.Rejected, rejected.State);
        Assert.Null(rejected.AssignedTripVersion);
        Assert.Throws<InvalidOperationException>(() => rejected.Accept(rejected.CaptainId, 2, 8, Now));
        var competing = Offer();
        competing.Supersede(1, Now);
        Assert.Equal(DispatchOfferState.Superseded, competing.State);
        Assert.Throws<InvalidOperationException>(() => competing.Accept(competing.CaptainId, 2, 8, Now));
        var expired = Offer();
        expired.Supersede(1, expired.ExpiresAt);
        Assert.Equal(DispatchOfferState.Expired, expired.State);
    }

    [Fact]
    public void Invalid_id_revision_and_sub_microsecond_lifetime_are_rejected()
    {
        DispatchOffer Create(Guid id, long tripVersion, DateTimeOffset expiry) =>
            new(id, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), tripVersion, 1, 1, 1, Pickup, Now, expiry);
        Assert.Throws<ArgumentException>(() => Create(Guid.Empty, 1, Now.AddSeconds(1)));
        Assert.Throws<ArgumentException>(() => Create(Guid.NewGuid(), 0, Now.AddSeconds(1)));
        Assert.Throws<ArgumentException>(() => Create(Guid.NewGuid(), 1, Now.AddTicks(9)));
        var offer = Create(Guid.NewGuid(), 1, Now.AddTicks(19));
        Assert.Equal(Now.AddTicks(10), offer.ExpiresAt);
    }
}
