using Nuqla.Domain.Support;

namespace Nuqla.UnitTests.Support;

public sealed class NotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 3, 0, 0, TimeSpan.Zero);
    private readonly Guid _owner = Guid.NewGuid();

    [Fact]
    public void ReadIsPrivateAndIdempotent()
    {
        var notice = new RecipientNotice(_owner, "الدعم", "تم تحديث تذكرتك", "support", Now);
        Assert.Throws<UnauthorizedAccessException>(() => notice.MarkRead(Guid.NewGuid(), Now));
        Assert.Null(notice.ReadAt);
        notice.MarkRead(_owner, Now.AddMinutes(1));
        notice.MarkRead(_owner, Now.AddMinutes(2));
        Assert.Equal(Now.AddMinutes(1), notice.ReadAt);
        Assert.Equal(NoticeDeliveryStatus.Pending, notice.DeliveryStatus);
    }

    [Fact]
    public void DeliveryCannotBeClaimedOnCreationOrDowngradedAfterSuccess()
    {
        var notice = new RecipientNotice(_owner, "Title", "Body", "support", Now);
        Assert.Equal(NoticeDeliveryStatus.Pending, notice.DeliveryStatus);
        notice.RecordDeliveryResult(NoticeDeliveryStatus.Failed, Now.AddSeconds(1));
        notice.RecordDeliveryResult(NoticeDeliveryStatus.Delivered, Now.AddSeconds(2));
        notice.RecordDeliveryResult(NoticeDeliveryStatus.Failed, Now.AddSeconds(3));
        Assert.Equal(NoticeDeliveryStatus.Delivered, notice.DeliveryStatus);
        Assert.Equal(Now.AddSeconds(2), notice.DeliveryUpdatedAt);
        Assert.Throws<ArgumentException>(() =>
            notice.RecordDeliveryResult(NoticeDeliveryStatus.Delivered, Now));
    }

    [Fact]
    public void ResourceReferenceMustBeComplete()
    {
        Assert.Throws<ArgumentException>(() =>
            new RecipientNotice(_owner, "Title", "Body", "support", Now, Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() =>
            new RecipientNotice(_owner, "Title", "Body", "support", Now, null, "ticket"));
    }

    [Fact]
    public void PreviewRejectsOtherStaffChangedAudienceCountExpiryAndReplay()
    {
        var draft = new NoticeDraft(_owner, "Title", "Body", "riders", 3, Now);
        Assert.Throws<UnauthorizedAccessException>(() => draft.Confirm(Guid.NewGuid(), 3, Now));
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, 4, Now));
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, 3, draft.ExpiresAt));
        Assert.Null(draft.ConfirmedAt);
        draft.Confirm(_owner, 3, Now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, 3, Now.AddMinutes(2)));
    }

    [Fact]
    public void PreviewRejectsInvalidAudienceAndEmptyRecipients()
    {
        Assert.Throws<ArgumentException>(() => new NoticeDraft(_owner, "Title", "Body", "any", 1, Now));
        var draft = new NoticeDraft(_owner, "Title", "Body", "all", 0, Now);
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, 0, Now));
    }

    [Fact]
    public void PreviewCannotConfirmAfterScheduledTime()
    {
        var draft = new NoticeDraft(_owner, "Title", "Body", "staff", 1, Now,
            scheduledAt: Now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, 1, Now.AddMinutes(2)));
    }
}
