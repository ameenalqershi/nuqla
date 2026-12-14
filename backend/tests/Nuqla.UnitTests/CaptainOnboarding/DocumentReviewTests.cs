using Nuqla.Domain.CaptainOnboarding;

namespace Nuqla.UnitTests.CaptainOnboarding;

public sealed class DocumentReviewTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
    private static DocumentReview New(Guid? vehicle = null, long? revision = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), vehicle, revision, "configured-kind", Guid.NewGuid(), Now, Now.AddMinutes(1));

    [Fact]
    public void ApprovalBindsExactOwnerVehicleRevisionAndHalfOpenExpiry()
    {
        var vehicle = Guid.NewGuid();
        var d = New(vehicle, 3);
        Assert.False(d.IsApprovedFor(d.CaptainId, vehicle, 3, Now));
        d.Decide(1, true, Guid.NewGuid(), Guid.NewGuid(), Now);
        Assert.Equal(2, d.Version);
        Assert.True(d.IsApprovedFor(d.CaptainId, vehicle, 3, Now.AddMinutes(1).AddTicks(-10)));
        Assert.False(d.IsApprovedFor(Guid.NewGuid(), vehicle, 3, Now));
        Assert.False(d.IsApprovedFor(d.CaptainId, Guid.NewGuid(), 3, Now));
        Assert.False(d.IsApprovedFor(d.CaptainId, vehicle, 4, Now));
        Assert.False(d.IsApprovedFor(d.CaptainId, vehicle, 3, Now.AddMinutes(1)));
        Assert.False(d.IsApprovedFor(d.CaptainId, vehicle, 3, Now.AddTicks(-10)));
    }

    [Fact]
    public void InvalidAndStaleDecisionsDoNotMutateAndRevocationCannotBeUndone()
    {
        var d = New();
        var reviewer = Guid.NewGuid();
        var audit = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => d.Decide(1, true, d.CaptainId, audit, Now));
        Assert.Throws<ArgumentException>(() => d.Decide(1, false, reviewer, audit, Now));
        Assert.Throws<InvalidOperationException>(() => d.Decide(1, true, reviewer, audit, d.ExpiresAt));
        Assert.Equal(1, d.Version);
        Assert.Equal(DocumentReviewState.Pending, d.State);
        d.Decide(1, true, reviewer, audit, Now);
        Assert.Throws<InvalidOperationException>(() => d.Revoke(1, reviewer, Guid.NewGuid(), Now, "revoked"));
        Assert.Throws<ArgumentException>(() => d.Revoke(2, reviewer, audit, Now, "revoked"));
        d.Revoke(2, reviewer, Guid.NewGuid(), Now, "revoked");
        Assert.Equal(3, d.Version);
        Assert.False(d.IsApprovedFor(d.CaptainId, null, null, Now));
        Assert.Throws<InvalidOperationException>(() => d.Decide(3, true, reviewer, Guid.NewGuid(), Now));
        Assert.Equal("revoked", d.Reason);
    }

    [Fact]
    public void RejectionRequiresReasonAndIsTerminalForThatSubmission()
    {
        var d = New();
        d.Decide(1, false, Guid.NewGuid(), Guid.NewGuid(), Now, "invalid-document");
        Assert.Equal(DocumentReviewState.Rejected, d.State);
        Assert.False(d.IsApprovedFor(d.CaptainId, null, null, Now));
        Assert.Throws<InvalidOperationException>(() => d.Decide(2, true, Guid.NewGuid(), Guid.NewGuid(), Now));
    }

    [Fact]
    public void InvalidScopeAndSubMicrosecondExpiryCannotCreateReview()
    {
        Assert.Throws<ArgumentException>(() => New(Guid.NewGuid(), null));
        Assert.Throws<ArgumentException>(() => New(null, 1));
        Assert.Throws<ArgumentException>(() => new DocumentReview(Guid.NewGuid(), Guid.NewGuid(), null, null,
            "configured-kind", Guid.NewGuid(), Now, Now.AddTicks(1)));
    }
}
