using Nuqla.Domain.Identity;

namespace Nuqla.UnitTests.Identity;

/// <summary>When a session ended and when its refresh token was used are evidence: never before the session
/// existed, and never rewritten. Signing out still always works.</summary>
public sealed class LoginSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static LoginSession Session() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new string('a', 64), new string('b', 64), Now);

    [Fact]
    public void ASessionCannotEndBeforeItWasCreated()
    {
        var session = Session();
        Assert.Throws<ArgumentOutOfRangeException>(() => session.Revoke(Now.AddTicks(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => session.Rotate(Now.AddTicks(-1)));
        Assert.Null(session.RevokedAt); Assert.Null(session.UsedAt);
        session.Revoke(Now);
        Assert.Equal(Now, session.RevokedAt);
    }

    [Fact]
    public void TheFirstRevocationStays()
    {
        var session = Session();
        session.Revoke(Now.AddSeconds(1)); session.Revoke(Now.AddSeconds(2)); session.End(Now.AddSeconds(3));
        Assert.Equal(Now.AddSeconds(1), session.RevokedAt);
        // A revoked session cannot be continued.
        Assert.Throws<InvalidOperationException>(() => session.Rotate(Now.AddSeconds(4)));
        Assert.Null(session.UsedAt);
    }

    [Fact]
    public void ARefreshTokenIsUsedOnce()
    {
        var session = Session();
        session.Rotate(Now.AddSeconds(1));
        Assert.Throws<InvalidOperationException>(() => session.Rotate(Now.AddSeconds(2)));
        session.Revoke(Now.AddSeconds(3));
        Assert.Equal((Now.AddSeconds(1), Now.AddSeconds(1)), (session.UsedAt!.Value, session.RevokedAt!.Value));
    }

    [Fact]
    public void SigningOutWorksOnAServerWhoseClockIsBehind()
    {
        var session = Session();
        session.End(Now.AddMinutes(-3));
        Assert.Equal(Now, session.RevokedAt);
    }
}
