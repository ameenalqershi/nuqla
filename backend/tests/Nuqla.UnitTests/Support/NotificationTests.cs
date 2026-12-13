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
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var draft = new NoticeDraft(_owner, "Title", "Body", "riders", ids, Now);
        Assert.Throws<UnauthorizedAccessException>(() => draft.Confirm(Guid.NewGuid(), ids, Now));
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, [..ids, Guid.NewGuid()], Now));
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, ids, draft.ExpiresAt));
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, [ids[0], ids[1], Guid.NewGuid()], Now));
        Assert.Null(draft.ConfirmedAt);
        draft.Confirm(_owner, ids.Reverse().ToArray(), Now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, ids, Now.AddMinutes(2)));
    }

    [Fact]
    public void PreviewRejectsInvalidAudienceAndEmptyRecipients()
    {
        Assert.Throws<ArgumentException>(() => new NoticeDraft(_owner, "Title", "Body", "any", [Guid.NewGuid()], Now));
        var draft = new NoticeDraft(_owner, "Title", "Body", "all", [], Now);
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, [], Now));
    }

    [Fact]
    public void PreviewCannotConfirmAfterScheduledTime()
    {
        var ids = new[] { Guid.NewGuid() };
        var draft = new NoticeDraft(_owner, "Title", "Body", "staff", ids, Now,
            scheduledAt: Now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, ids, Now.AddMinutes(2)));
    }
    [Fact]
    public void PreviewTimesMatchDatabasePrecisionWithoutEarlyPublication()
    {
        var ids = new[] { Guid.NewGuid() };
        var created = Now.AddTicks(9);
        var scheduled = Now.AddMinutes(1).AddTicks(1);
        var draft = new NoticeDraft(_owner, "Title", "Body", "staff", ids, created, scheduledAt: scheduled);
        Assert.Equal(Now, draft.CreatedAt);
        Assert.Equal(scheduled.AddTicks(9), draft.ScheduledAt);
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(_owner, ids, draft.ExpiresAt));
        draft.Confirm(_owner, ids, Now.AddSeconds(1).AddTicks(3));
        Assert.Equal(Now.AddSeconds(1), draft.ConfirmedAt);
    }
}
