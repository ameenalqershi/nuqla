using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;

namespace Nuqla.UnitTests.Regression.Round09;

public sealed class SessionAndAttachmentBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();
    private static string Hash => new('a', 64);
    private static LoginSession Session() => new(G(), G(), G(), Hash, new string('b', 64), Now);

    // Independent domain defenses: callers normally supply valid trusted clock values.
    [Theory]
    [InlineData(-1)]
    [InlineData(-60)]
    public void SessionCannotBeRevokedBeforeCreation(int seconds)
    {
        var session = Session();
        Assert.ThrowsAny<Exception>(() => session.Revoke(Now.AddSeconds(seconds)));
        Assert.Null(session.RevokedAt);
    }

    [Fact]
    public void RotationCannotPredateSessionCreation()
    {
        var session = Session();
        Assert.ThrowsAny<Exception>(() => session.Rotate(Now.AddTicks(-1)));
        Assert.Null(session.RevokedAt);
        Assert.Null(session.UsedAt);
    }

    [Fact]
    public void RepeatedRevocationPreservesOriginalRevocationEvidence()
    {
        var session = Session();
        session.Revoke(Now.AddSeconds(1));
        try { session.Revoke(Now.AddSeconds(2)); }
        catch (InvalidOperationException) { }
        Assert.Equal(Now.AddSeconds(1), session.RevokedAt);
    }

    [Fact]
    public void RotationCannotOverwriteOriginalUsedAtEvidence()
    {
        var session = Session();
        session.Rotate(Now.AddSeconds(1));
        try { session.Rotate(Now.AddSeconds(2)); }
        catch (InvalidOperationException) { }
        Assert.Equal(Now.AddSeconds(1), session.UsedAt);
        Assert.Equal(Now.AddSeconds(1), session.RevokedAt);
    }

    [Fact]
    public void ValidRotationRecordsBothTimestamps()
    {
        var session = Session();
        session.Rotate(Now.AddSeconds(1));
        Assert.Equal(Now.AddSeconds(1), session.RevokedAt);
        Assert.Equal(Now.AddSeconds(1), session.UsedAt);
    }

    private static SupportAttachment Verifying()
    {
        var a = new SupportAttachment(G(), "receipt.png", "image/png", 100, Hash, Now);
        a.BeginVerification(a.OwnerId, Now);
        return a;
    }

    // NUL cannot be persisted in PostgreSQL text. Storage adapters must not
    // be able to turn malformed evidence into a Ready attachment.
    [Theory]
    [InlineData("\0")]
    [InlineData("version\0suffix")]
    public void UnpersistableObjectVersionCannotMarkAttachmentReady(string version)
    {
        var a = Verifying();
        Assert.ThrowsAny<ArgumentException>(() => a.ApplyVerifiedEvidence(version, 100, "image/png", Hash, true));
        Assert.Equal(AttachmentUploadStatus.Verifying, a.Status);
        Assert.Equal(2L, a.Version);
        Assert.Null(a.ObjectVersion);
    }

    [Theory]
    [InlineData(99, "image/png", true)]
    [InlineData(100, "image/jpeg", true)]
    [InlineData(100, "image/png", false)]
    public void MismatchedStorageEvidenceNeverBecomesReadable(long size, string type, bool clean)
    {
        var a = Verifying();
        a.ApplyVerifiedEvidence("v1", size, type, Hash, clean);
        Assert.Equal(AttachmentUploadStatus.Rejected, a.Status);
        Assert.Null(a.ObjectVersion);
        Assert.Equal("verification_failed", a.FailureCode);
    }

    [Fact]
    public void VerifiedAttachmentCanOnlyBeLinkedToOneTicket()
    {
        var a = Verifying();
        a.ApplyVerifiedEvidence("v1", 100, "image/png", Hash, true);
        var ticket = G();
        a.Link(a.OwnerId, ticket);
        Assert.Throws<InvalidOperationException>(() => a.Link(a.OwnerId, G()));
        Assert.Equal(ticket, a.TicketId);
        Assert.Equal(AttachmentUploadStatus.Ready, a.Status);
    }

    [Fact]
    public void ExpiredPendingUploadCannotEnterVerification()
    {
        var a = new SupportAttachment(G(), "receipt.png", "image/png", 100, Hash, Now);
        a.BeginVerification(a.OwnerId, a.ExpiresAt);
        Assert.Equal(AttachmentUploadStatus.Expired, a.Status);
        Assert.Throws<InvalidOperationException>(() => a.ApplyVerifiedEvidence("v1", 100, "image/png", Hash, true));
        Assert.Null(a.ObjectVersion);
    }
}
