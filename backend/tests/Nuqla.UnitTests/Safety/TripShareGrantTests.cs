using Nuqla.Domain.Safety;

namespace Nuqla.UnitTests.Safety;

public sealed class TripShareGrantTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Trip = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    private static TripShareGrant Issue(out string token) =>
        TripShareGrant.Issue(Trip, Actor, Now, Now.AddMinutes(10), TimeSpan.FromMinutes(15), out token);

    [Fact]
    public void OpaqueTokenIsRandomAndNotStoredInGrant()
    {
        var first = Issue(out var token);
        var second = Issue(out var other);
        Assert.Equal(64, token.Length);
        Assert.NotEqual(token, other);
        Assert.NotEqual(token, first.TokenHash);
        Assert.NotEqual(first.TokenHash, second.TokenHash);
        Assert.Equal(Trip, first.TripId);
        Assert.Equal(Actor, first.IssuerId);
        Assert.True(first.CanResolve(Trip, token, Now, true));
        Assert.False(first.CanResolve(Trip, other, Now, true));
    }

    [Fact]
    public void ScopeLifecycleAndExpiryFailClosed()
    {
        var grant = Issue(out var token);
        Assert.False(grant.CanResolve(Guid.NewGuid(), token, Now, true));
        Assert.False(grant.CanResolve(Trip, token, Now, false));
        Assert.False(grant.CanResolve(Trip, token, Now.AddTicks(-1), true));
        Assert.True(grant.CanResolve(Trip, token, grant.ExpiresAt.AddTicks(-1), true));
        Assert.False(grant.CanResolve(Trip, token, grant.ExpiresAt, true));
        Assert.False(grant.CanResolve(Trip, token, grant.ExpiresAt.AddTicks(1), true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a token")]
    [InlineData("GGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGG")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void InvalidTokensAreRejected(string? candidate)
    {
        var grant = Issue(out _);
        Assert.False(grant.CanResolve(Trip, candidate, Now, true));
    }

    [Fact]
    public void RevocationIsAuthorizedScopedAndIdempotent()
    {
        var grant = Issue(out var token);
        Assert.False(grant.TryRevoke(Trip, false, Now));
        Assert.False(grant.TryRevoke(Guid.NewGuid(), true, Now));
        Assert.False(grant.TryRevoke(Trip, true, Now.AddTicks(-1)));
        Assert.True(grant.CanResolve(Trip, token, Now, true));
        Assert.True(grant.TryRevoke(Trip, true, Now.AddMinutes(1)));
        Assert.True(grant.TryRevoke(Trip, true, Now.AddMinutes(2)));
        Assert.Equal(Now.AddMinutes(1), grant.RevokedAt);
        Assert.False(grant.CanResolve(Trip, token, Now.AddMinutes(2), true));
    }

    [Fact]
    public void InvalidIdentityAndLifetimeCannotIssue()
    {
        Assert.Throws<ArgumentException>(() => TripShareGrant.Issue(Guid.Empty, Actor, Now, Now.AddMinutes(1), TimeSpan.FromMinutes(2), out _));
        Assert.Throws<ArgumentException>(() => TripShareGrant.Issue(Trip, Guid.Empty, Now, Now.AddMinutes(1), TimeSpan.FromMinutes(2), out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => TripShareGrant.Issue(Trip, Actor, Now, Now, TimeSpan.FromMinutes(2), out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => TripShareGrant.Issue(Trip, Actor, Now, Now.AddMinutes(3), TimeSpan.FromMinutes(2), out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => TripShareGrant.Issue(Trip, Actor, Now, Now.AddTicks(1), TimeSpan.Zero, out _));
    }
}
