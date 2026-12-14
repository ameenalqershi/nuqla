using Nuqla.Domain.Authorization;

namespace Nuqla.UnitTests.Authorization;

public sealed class ResourceGrantTests
{
    [Fact]
    public void Exact_actor_operation_resource_and_time_are_required_and_revocation_is_final()
    {
        var actor = Guid.NewGuid(); var resource = Guid.NewGuid(); var issuer = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var grant = new ResourceGrant(actor, "cap-01.reviewCaptain", "captain", resource, issuer, now);
        Assert.True(grant.Allows(actor, "cap-01.reviewCaptain", "captain", resource, now));
        Assert.False(grant.Allows(Guid.NewGuid(), "cap-01.reviewCaptain", "captain", resource, now));
        Assert.False(grant.Allows(actor, "cap-01.reviewDocument", "captain", resource, now));
        Assert.False(grant.Allows(actor, "cap-01.reviewCaptain", "vehicle", resource, now));
        Assert.False(grant.Allows(actor, "cap-01.reviewCaptain", "captain", Guid.NewGuid(), now));
        Assert.False(grant.Allows(actor, "cap-01.reviewCaptain", "captain", resource, now.AddTicks(-1)));
        Assert.Throws<InvalidOperationException>(() => grant.Revoke(issuer, 2, now));
        grant.Revoke(issuer, 1, now);
        Assert.Equal(2, grant.Version);
        Assert.False(grant.Allows(actor, "cap-01.reviewCaptain", "captain", resource, now));
        Assert.Throws<InvalidOperationException>(() => grant.Revoke(issuer, 2, now));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("cap-01.*")]
    [InlineData(" ")]
    [InlineData("scope/any")]
    [InlineData("")]
    public void Wildcard_or_invalid_permission_is_rejected(string permission)
        => Assert.Throws<ArgumentException>(() => new ResourceGrant(Guid.NewGuid(), permission, "captain",
            Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow));

    [Fact]
    public void Self_grant_is_rejected()
    {
        var actor = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => new ResourceGrant(actor, "read", "captain", Guid.NewGuid(), actor, DateTimeOffset.UtcNow));
    }
}
