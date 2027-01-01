using Nuqla.Domain.Safety;

namespace Nuqla.UnitTests.Regression.Round14;

/// <summary>A link answers the same before it is stored and after it is read back: PostgreSQL keeps
/// microseconds, so the grant has to hold what the database will hold.</summary>
public sealed class TripShareGrantInstantTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Life = TimeSpan.FromHours(3);
    private static DateTimeOffset Stored(DateTimeOffset at) => new(at.UtcTicks - at.UtcTicks % 10, TimeSpan.Zero);

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(9)]
    public void AGrantHoldsTheInstantsTheDatabaseWillHold(int ticks)
    {
        var now = Now.AddTicks(ticks);
        var grant = TripShareGrant.Issue(Guid.NewGuid(), Guid.NewGuid(), now, now + Life, Life, out _);
        Assert.Equal((Stored(now), Stored(now + Life)), (grant.CreatedAt, grant.ExpiresAt));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    public void AGrantIsReadableFromItsStoredFirstInstant(int ticks)
    {
        var trip = Guid.NewGuid(); var now = Now.AddTicks(ticks);
        var grant = TripShareGrant.Issue(trip, Guid.NewGuid(), now, now + Life, Life, out var token);
        Assert.True(grant.CanResolve(trip, token, Stored(now), true));
        Assert.False(grant.CanResolve(trip, token, Stored(now).AddTicks(-1), true));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    public void AGrantEndsAtItsStoredExpiryAndNotAFewTicksLater(int ticks)
    {
        var trip = Guid.NewGuid(); var now = Now.AddTicks(ticks);
        var grant = TripShareGrant.Issue(trip, Guid.NewGuid(), now, now + Life, Life, out var token);
        Assert.True(grant.CanResolve(trip, token, Stored(now + Life).AddTicks(-1), true));
        Assert.False(grant.CanResolve(trip, token, Stored(now + Life), true));
    }

    [Fact]
    public void AGrantCanBeRevokedFromItsStoredFirstInstant()
    {
        var trip = Guid.NewGuid(); var now = Now.AddTicks(7);
        var grant = TripShareGrant.Issue(trip, Guid.NewGuid(), now, now + Life, Life, out var token);
        Assert.True(grant.TryRevoke(trip, true, Stored(now)));
        Assert.False(grant.CanResolve(trip, token, now, true));
    }

    [Fact]
    public void TheLongestLifetimeIsStillAllowedInTheMiddleOfAMicrosecond()
    {
        var now = Now.AddTicks(9);
        var grant = TripShareGrant.Issue(Guid.NewGuid(), Guid.NewGuid(), now, now + Life, Life, out _);
        Assert.Equal(Life, grant.ExpiresAt - grant.CreatedAt);
        Assert.Throws<ArgumentOutOfRangeException>(() => TripShareGrant.Issue(Guid.NewGuid(), Guid.NewGuid(), now, now + Life + TimeSpan.FromTicks(1), Life, out _));
    }

    [Fact]
    public void AnotherOffsetIsTheSameInstant()
    {
        var local = Now.ToOffset(TimeSpan.FromHours(3));
        var grant = TripShareGrant.Issue(Guid.NewGuid(), Guid.NewGuid(), local, local + Life, Life, out _);
        Assert.Equal((Now, TimeSpan.Zero), (grant.CreatedAt, grant.CreatedAt.Offset));
    }
}
