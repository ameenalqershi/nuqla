using Nuqla.Domain.Support;

namespace Nuqla.UnitTests.Support;

public sealed class SupportAttachmentTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-13T04:00:00Z");
    private static readonly string Hash = new('a', 64);
    private static SupportAttachment Create(Guid owner) =>
        new(owner, "receipt.pdf", "application/pdf", 100, Hash, Now);

    [Fact]
    public void OnlyOwnerCanFinalizeAndExpiredUploadCannotBecomeReady()
    {
        var owner = Guid.NewGuid();
        var upload = Create(owner);
        Assert.Throws<UnauthorizedAccessException>(() => upload.BeginVerification(Guid.NewGuid(), Now));
        upload.BeginVerification(owner, upload.ExpiresAt);
        Assert.Equal(AttachmentUploadStatus.Expired, upload.Status);
        Assert.Throws<InvalidOperationException>(() => upload.ApplyVerifiedEvidence("v1", 100, "application/pdf", Hash, true));
    }

    [Theory]
    [InlineData(101, "application/pdf", true)]
    [InlineData(100, "image/png", true)]
    [InlineData(100, "application/pdf", false)]
    public void BadEvidenceNeverBecomesReadable(long size, string mime, bool clean)
    {
        var owner = Guid.NewGuid();
        var upload = Create(owner);
        upload.BeginVerification(owner, Now);
        upload.ApplyVerifiedEvidence("v1", size, mime, Hash, clean);
        Assert.Equal(AttachmentUploadStatus.Rejected, upload.Status);
        Assert.Null(upload.ObjectVersion);
        Assert.Throws<InvalidOperationException>(() => upload.Link(owner, Guid.NewGuid()));
    }

    [Fact]
    public void ReadyAttachmentCannotBeStolenOrLinkedAcrossTickets()
    {
        var owner = Guid.NewGuid();
        var upload = Create(owner);
        var ticket = Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(() => upload.Link(owner, ticket));
        upload.BeginVerification(owner, Now);
        upload.ApplyVerifiedEvidence("immutable-version", 100, "application/pdf", Hash, true);
        Assert.Equal(AttachmentUploadStatus.Ready, upload.Status);
        Assert.Throws<UnauthorizedAccessException>(() => upload.Link(Guid.NewGuid(), ticket));
        upload.Link(owner, ticket);
        var version = upload.Version;
        upload.Link(owner, ticket);
        Assert.Equal(version, upload.Version);
        Assert.Throws<InvalidOperationException>(() => upload.Link(owner, Guid.NewGuid()));
        Assert.Equal(ticket, upload.TicketId);
    }

    [Fact]
    public void DigestMismatchIsRejectedAndUnsafeMetadataIsDenied()
    {
        var owner = Guid.NewGuid();
        var upload = Create(owner);
        upload.BeginVerification(owner, Now);
        upload.ApplyVerifiedEvidence("v1", 100, "application/pdf", new string('b', 64), true);
        Assert.Equal(AttachmentUploadStatus.Rejected, upload.Status);
        Assert.Throws<ArgumentException>(() => new SupportAttachment(owner, "../file.pdf", "application/pdf", 100, Hash, Now));
        Assert.Throws<ArgumentException>(() => new SupportAttachment(owner, "file.html", "text/html", 100, Hash, Now));
        Assert.Throws<ArgumentException>(() => new SupportAttachment(owner, "file.pdf", "application/pdf", SupportAttachment.MaxBytes + 1, Hash, Now));
    }

    [Fact]
    public void AnObjectVersionTheDatabaseCannotHoldNeverBecomesReady()
    {
        var owner = Guid.NewGuid();
        foreach (var version in new[] { "\0", "v1\0x", "v1" + (char)0xD800, (char)0xDC00 + "v1" })
        {
            var upload = Create(owner);
            upload.BeginVerification(owner, Now);
            Assert.Throws<ArgumentException>(() => upload.ApplyVerifiedEvidence(version, 100, "application/pdf", Hash, true));
            Assert.Equal((AttachmentUploadStatus.Verifying, 2L), (upload.Status, upload.Version));
            Assert.Null(upload.ObjectVersion);
        }
    }
}
