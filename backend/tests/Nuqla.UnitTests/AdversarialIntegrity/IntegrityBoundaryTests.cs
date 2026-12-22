using Nuqla.Domain.Administration;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Support;

namespace Nuqla.UnitTests.AdversarialIntegrity;

/// <summary>The fixes of #117 refuse only what is earlier or unstorable: the exact boundary stays allowed.</summary>
public sealed class IntegrityBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 0, 0, 0, TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();

    [Fact]
    public void Each_step_may_happen_at_the_same_instant_as_the_one_before()
    {
        var review = new RiskReview("duplicate_payment", G(), G(), "rider", 100, "two trial payments", Now);
        review.Decide(G(), null, Now);
        Assert.Equal(RiskReviewStatus.Cleared, review.Status);

        var record = new ProviderRecord(G(), G(), "test-reference", 100, 100, Now);
        record.Approve(G(), Now);
        Assert.NotNull(record.ApprovedAt);

        var payment = PaymentOperation.Reserve(G(), G(), G(), G(), G(), PaymentKind.Fare, null, 200, Now);
        payment.Confirm(PaymentStatus.Succeeded, Now.AddSeconds(10));
        Assert.Equal(100, new RefundRequest(payment, 100, "duplicate", true, G(), Now.AddSeconds(10)).AmountMinor);

        var deletion = new AccountDeletion(G(), G(), null, "notes", Now);
        deletion.Erased(deletion.DueAt);
        Assert.Equal((deletion.DueAt, (string?)null), (deletion.ErasedAt!.Value, deletion.Notes));

        var device = new PushDevice(G(), G(), new string('a', 30), "android", Now);
        var next = G();
        device.Bind(next, G(), "ios", Now);
        Assert.Equal(next, device.ActorId);
    }

    [Fact]
    public void A_report_is_downloadable_from_the_microsecond_it_was_stored_as_ready()
    {
        var owner = G();
        var export = new ReportExport(owner, new ReportSelection("trips", Now.AddDays(-1), Now), "csv");
        export.Start();
        var finished = Now.AddTicks(7);
        export.Complete(finished, Now.AddMinutes(5));
        Assert.Equal(Now, export.ReadyAt);
        Assert.True(export.CanDownload(owner, Now));
        Assert.False(export.CanDownload(owner, Now.AddTicks(-1)));
    }

    [Fact]
    public void A_share_link_needs_one_stored_microsecond_and_no_more()
    {
        Assert.ThrowsAny<ArgumentException>(() => TripShareGrant.Issue(G(), G(), Now, Now.AddTicks(9), TimeSpan.FromMinutes(1), out _));
        var grant = TripShareGrant.Issue(G(), G(), Now, Now.AddTicks(10), TimeSpan.FromMinutes(1), out _);
        Assert.True(grant.ExpiresAt > grant.CreatedAt);
    }

    [Theory]
    [InlineData("+967771234567", true)]
    [InlineData("+967771234567\n", false)]
    [InlineData("+966771234567", false)]
    [InlineData("+96777123456x", false)]
    public void A_payout_account_holds_a_yemeni_mobile_number_only(string phone, bool valid)
    {
        var account = new PayoutAccount(G(), G(), "+967770000001", Now);
        var before = (account.Phone, account.Version);
        var error = Record.Exception(() => account.Change(G(), phone));
        Assert.Equal(valid, error is null);
        if (!valid) Assert.Equal(before, (account.Phone, account.Version));
    }
}
