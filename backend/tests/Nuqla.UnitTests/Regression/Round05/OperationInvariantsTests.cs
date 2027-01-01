using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Places;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;

namespace Nuqla.UnitTests.Regression.Round05;

public sealed class OperationInvariantsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static Guid Id() => Guid.NewGuid();

    // PostgreSQL text cannot persist U+0000. These aggregates must reject it at their boundary.
    [Theory]
    [InlineData("a\0b")]
    [InlineData("\0")]
    public void ExpenseRejectsUnpersistableNotes(string notes) =>
        Assert.Throws<ArgumentException>(() => new CaptainExpense(Id(), 100, "fuel", Now, notes, Now));

    [Theory]
    [InlineData("a\0b")]
    [InlineData("\0")]
    public void TransferRejectsUnpersistableNotes(string notes) =>
        Assert.Throws<ArgumentException>(() => new WalletTransfer(Id(), Id(), 100, notes, Now, TimeSpan.FromMinutes(5)));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoticeDraftRejectsUnpersistableText(bool title) =>
        Assert.Throws<ArgumentException>(() => new NoticeDraft(Id(), title ? "a\0b" : "Title",
            title ? "Body" : "a\0b", "riders", new[] { Id() }, Now));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InboxNoticeRejectsUnpersistableText(bool title) =>
        Assert.Throws<ArgumentException>(() => new RecipientNotice(Id(), title ? "a\0b" : "Title",
            title ? "Body" : "a\0b", "trip", Now));

    [Fact]
    public void TripStartNonceCannotBeMutatedThroughGetter()
    {
        var original = Enumerable.Repeat((byte)19, 32).ToArray();
        var challenge = new TripStartChallenge(Id(), 3, original, Now, TimeSpan.FromMinutes(2), 3);
        var exposed = challenge.Nonce;
        exposed[0] = 90;
        Assert.Equal((byte)19, challenge.Nonce[0]);
    }

    [Fact]
    public void TripStartNonceIsCopiedAtIssuance()
    {
        var original = Enumerable.Repeat((byte)19, 32).ToArray();
        var challenge = new TripStartChallenge(Id(), 3, original, Now, TimeSpan.FromMinutes(2), 3);
        original[0] = 90;
        Assert.Equal((byte)19, challenge.Nonce[0]);
    }

    [Fact]
    public void StaffPermissionAssignmentDoesNotAliasCallerArray()
    {
        var account = new UserAccount(Id(), "admin:test", "control", Now);
        var permissions = new[] { "read" };
        account.SetPermissions(permissions);
        var version = account.Version;
        permissions[0] = "write";
        Assert.Equal(version, account.Version);
        Assert.Equal("read", Assert.Single(account.Permissions));
    }

    [Fact]
    public void StaffPermissionReadDoesNotAllowUnversionedMutation()
    {
        var account = new UserAccount(Id(), "admin:test", "control", Now);
        account.SetPermissions(new[] { "read" });
        var version = account.Version;
        account.Permissions[0] = "write";
        Assert.Equal(version, account.Version);
        Assert.Equal("read", Assert.Single(account.Permissions));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(1000000001L)]
    public void ExpenseRejectsOutOfRangeAmount(long amount) =>
        Assert.Throws<ArgumentException>(() => new CaptainExpense(Id(), amount, "fuel", Now, null, Now));

    [Fact]
    public void TransferExpiredAtExactBoundaryDoesNotComplete()
    {
        var transfer = new WalletTransfer(Id(), Id(), 100, null, Now, TimeSpan.FromMinutes(5));
        Assert.Throws<InvalidOperationException>(() => transfer.Complete(transfer.ExpiresAt));
        Assert.Null(transfer.CompletedAt);
    }

    [Fact]
    public void FailedPlaceUpdateRetainsAllOriginalFields()
    {
        var place = new SavedLocation(Id(), "Home", "home", Id(), "A", "Street", 15.3, 44.2);
        var previous = (place.Label, place.AddressId, place.Latitude, place.Longitude, place.Version);
        Assert.Throws<ArgumentException>(() => place.Update("Work", "work", Id(), "B", "Street 2", double.NaN, 44.3));
        Assert.Equal(previous, (place.Label, place.AddressId, place.Latitude, place.Longitude, place.Version));
    }

    [Fact]
    public void ReplacingNoticeAudienceWithSameCountIsRejected()
    {
        var actor = Id();
        var draft = new NoticeDraft(actor, "Title", "Body", "riders", new[] { Id(), Id() }, Now);
        Assert.Throws<InvalidOperationException>(() => draft.Confirm(actor, new[] { Id(), Id() }, Now));
        Assert.Null(draft.ConfirmedAt);
    }

    [Fact]
    public void ReportCannotBeDownloadedAtExpiryOrByAnotherActor()
    {
        var owner = Id();
        var report = new ReportExport(owner, new ReportSelection("trips", Now.AddDays(-1), Now), "csv");
        report.Start();
        report.Complete(Now, Now.AddMinutes(2));
        Assert.True(report.CanDownload(owner, Now));
        Assert.False(report.CanDownload(Id(), Now));
        Assert.False(report.CanDownload(owner, Now.AddMinutes(2)));
    }

    [Fact]
    public void ValidExpenseTransferAndNoticeStillAccepted()
    {
        Assert.Equal("Fuel", new CaptainExpense(Id(), 100, "fuel", Now, "Fuel", Now).Notes);
        Assert.Equal("Rent", new WalletTransfer(Id(), Id(), 100, "Rent", Now, TimeSpan.FromMinutes(5)).Notes);
        Assert.Equal("Body", new NoticeDraft(Id(), "Title", "Body", "riders", new[] { Id() }, Now).Body);
    }
}
