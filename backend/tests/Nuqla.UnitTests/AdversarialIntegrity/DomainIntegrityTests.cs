using Nuqla.Domain.Administration;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Promotions;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;

namespace Nuqla.UnitTests.AdversarialIntegrity;

public sealed class DomainIntegrityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 0, 0, 0, TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();

    // These tests require rejection BEFORE any mutation; a throw after mutation is not success.
    [Fact]
    public void Risk_decision_cannot_predate_detection()
    {
        var r = new RiskReview("duplicate_payment", G(), G(), "rider", 100, "two trial payments", Now);
        var before = (r.Status, r.Version, r.DecidedBy, r.DecidedAt, r.ReasonCode);
        var problem = Record.Exception(() => r.Decide(G(), "confirmed_fraud", Now.AddSeconds(-1)));
        Assert.True(problem is ArgumentException or InvalidOperationException,
            $"Expected rejection, actual status={r.Status} version={r.Version} decided={r.DecidedAt:O} created={r.CreatedAt:O}");
        Assert.Equal(before, (r.Status, r.Version, r.DecidedBy, r.DecidedAt, r.ReasonCode));
    }

    [Fact]
    public void Provider_reconciliation_cannot_be_approved_before_recorded()
    {
        var r = new ProviderRecord(G(), G(), "test-reference", 100, 100, Now);
        var problem = Record.Exception(() => r.Approve(G(), Now.AddSeconds(-1)));
        Assert.True(problem is ArgumentException or InvalidOperationException,
            $"Expected rejection; approved={r.ApprovedAt:O}, recorded={r.RecordedAt:O}, version={r.Version}");
        Assert.Null(r.ApprovedAt);
        Assert.Null(r.ApprovedBy);
        Assert.Equal(1L, r.Version);
    }

    [Fact]
    public void Refund_cannot_be_created_before_original_payment_succeeded()
    {
        var p = PaymentOperation.Reserve(G(), G(), G(), G(), G(), PaymentKind.Fare, null, 200, Now);
        p.Confirm(PaymentStatus.Succeeded, Now.AddSeconds(10));
        var problem = Record.Exception(() => new RefundRequest(p, 100, "duplicate", true, G(), Now.AddSeconds(5)));
        Assert.True(problem is ArgumentException or InvalidOperationException,
            "Refund was constructed at +5 seconds although the original payment succeeded at +10 seconds.");
    }

    [Fact]
    public void Account_erasure_must_respect_its_thirty_day_wait()
    {
        var d = new AccountDeletion(G(), G(), "privacy", "test notes", Now);
        var problem = Record.Exception(() => d.Erased(d.DueAt.AddSeconds(-1)));
        Assert.True(problem is ArgumentException or InvalidOperationException,
            $"Expected rejection; erased={d.ErasedAt:O} due={d.DueAt:O} notesPresent={d.Notes is not null}");
        Assert.Null(d.ErasedAt);
        Assert.Equal("test notes", d.Notes);
    }

    [Fact]
    public void Account_erasure_timestamp_is_immutable_once_completed()
    {
        var d = new AccountDeletion(G(), G(), null, "test notes", Now);
        d.Erased(d.DueAt);
        var done = d.ErasedAt;
        var problem = Record.Exception(() => d.Erased(d.DueAt.AddDays(1)));
        Assert.True(problem is InvalidOperationException or ArgumentException || d.ErasedAt == done,
            $"Repeated erasure rewrote completed timestamp {done:O} to {d.ErasedAt:O}");
        Assert.Equal(done, d.ErasedAt);
    }

    [Fact]
    public void Report_artifact_is_not_downloadable_before_it_became_ready()
    {
        var owner = G();
        var export = new ReportExport(owner, new ReportSelection("trips", Now.AddDays(-1), Now), "csv");
        export.Start();
        export.Complete(Now, Now.AddMinutes(5));
        Assert.True(export.CanDownload(owner, Now));
        Assert.False(export.CanDownload(owner, Now.AddSeconds(-1)));
    }

    [Fact]
    public void Payout_account_rejects_length_correct_non_phone_without_mutation()
    {
        var account = new PayoutAccount(G(), G(), "+967770000001", Now);
        var before = (account.Phone, account.ProviderId, account.Version);
        var problem = Record.Exception(() => account.Change(G(), new string('x', 13)));
        Assert.True(problem is ArgumentException or InvalidOperationException,
            $"Invalid phone accepted, length={account.Phone.Length}, changed version={account.Version}");
        Assert.Equal(before, (account.Phone, account.ProviderId, account.Version));
    }

    [Fact]
    public void Payout_cannot_reserve_a_destination_erased_for_privacy()
    {
        var account = new PayoutAccount(G(), G(), "+967770000001", Now);
        account.Erase();
        var problem = Record.Exception(() => new PayoutRequest(account, 100, Now.AddSeconds(1)));
        Assert.True(problem is ArgumentException or InvalidOperationException,
            "A new withdrawal reservation was constructed with an erased payout destination.");
    }

    [Fact]
    public void Stale_push_binding_cannot_replace_a_newer_binding()
    {
        var d = new PushDevice(G(), G(), new string('a', 30), "android", Now);
        var before = (d.ActorId, d.SessionFamilyId, d.UpdatedAt);
        var problem = Record.Exception(() => d.Bind(G(), G(), "ios", Now.AddSeconds(-1)));
        Assert.True(problem is ArgumentException or InvalidOperationException || (d.ActorId, d.SessionFamilyId, d.UpdatedAt) == before,
            $"Stale bind became owner at {d.UpdatedAt:O}; prior timestamp={before.UpdatedAt:O}");
        Assert.Equal(before, (d.ActorId, d.SessionFamilyId, d.UpdatedAt));
    }

    [Fact]
    public void Trip_share_expiry_must_remain_after_creation_at_database_precision()
    {
        var problem = Record.Exception(() => TripShareGrant.Issue(G(), G(), Now, Now.AddTicks(1), TimeSpan.FromMinutes(1), out _));
        Assert.True(problem is ArgumentException or InvalidOperationException,
            "A 100-nanosecond share lifetime is accepted although both timestamps have the same PostgreSQL microsecond.");
    }

    // Independent positive/negative controls keep the suite from treating all operations as broken.
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(59, true)]
    [InlineData(60, false)]
    [InlineData(61, false)]
    public void Dispatch_offer_window_is_half_open(int seconds, bool expected)
    {
        var captain = G();
        var offer = new DispatchOffer(G(), G(), G(), captain, G(), G(), 1, 1, 1, 1,
            new GeoCoordinate(15, 44), Now, Now.AddMinutes(1));
        Assert.Equal(expected, offer.IsAvailableTo(captain, Now.AddSeconds(seconds)));
        Assert.False(offer.IsAvailableTo(G(), Now.AddSeconds(seconds)));
    }

    [Theory]
    [InlineData(-61, 2, 5, LocationDecision.Stale)]
    [InlineData(6, 2, 5, LocationDecision.Future)]
    [InlineData(0, 2, 101, LocationDecision.InsufficientAccuracy)]
    [InlineData(0, 1, 5, LocationDecision.NonIncreasingSequence)]
    [InlineData(-1, 2, 5, LocationDecision.OutOfOrderTimestamp)]
    [InlineData(0, 2, 5, LocationDecision.Accepted)]
    public void Location_policy_rejects_untrusted_stream_order(int seconds, long sequence, double accuracy, LocationDecision expected)
    {
        var p = new LocationAcceptancePolicy(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(5), 100);
        var point = new GeoCoordinate(15, 44);
        var prior = new LocationObservation(point, Now, 5, 1);
        var proposed = new LocationObservation(point, Now.AddSeconds(seconds), accuracy, sequence);
        Assert.Equal(expected, p.Evaluate(proposed, Now, prior));
    }

    [Fact]
    public void Revoked_share_cannot_be_resolved_even_after_clock_rolls_back()
    {
        var trip = G();
        var grant = TripShareGrant.Issue(trip, G(), Now, Now.AddMinutes(5), TimeSpan.FromMinutes(5), out var token);
        Assert.True(grant.CanResolve(trip, token, Now, true));
        Assert.True(grant.TryRevoke(trip, true, Now.AddSeconds(10)));
        Assert.False(grant.CanResolve(trip, token, Now.AddSeconds(1), true));
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1, 1, false)]
    [InlineData(3, 0, false)]
    public void Coupon_quota_rejects_exhausted_accounts(int total, int own, bool expected)
    {
        var owner = G(); var city = G();
        var terms = new PromotionTerms(G(), "TEST", "Trial", Now.AddMinutes(-1), Now.AddMinutes(1), true,
            DiscountKind.Fixed, PromotionEligibility.All, null, 100, null, 3, 1, city);
        var facts = new CouponContext(owner, G(), owner, Now.AddMinutes(1), 200, 0, total, own, false, city);
        Assert.Equal(expected, CouponPolicy.Evaluate(terms, "TEST", facts, Now, DiscountRounding.Down).Eligible);
    }

    [Fact]
    public void Duplicate_campaign_completion_never_multiplies_progress()
    {
        var captain = G(); var trip = new CompletedTripFact(G(), captain, Now);
        var campaign = new IncentiveCampaign(G(), "Trial", Now.AddMinutes(-1), Now.AddMinutes(1), 2, 100);
        var progress = campaign.Evaluate(captain, Enumerable.Repeat(trip, 100), Now);
        Assert.Equal(1, progress.Progress);
        Assert.False(progress.TargetReached);
        Assert.Null(progress.EarnedRewardMinor);
    }

    [Theory]
    [InlineData("application/pdf", false)]
    [InlineData("image/png", true)]
    public void Attachment_requires_exact_content_type(string detected, bool accepted)
    {
        var owner = G(); var hash = new string('a', 64);
        var a = new SupportAttachment(owner, "receipt.png", "image/png", 10, hash, Now);
        a.BeginVerification(owner, Now);
        a.ApplyVerifiedEvidence("immutable-version", 10, detected, hash, true);
        Assert.Equal(accepted ? AttachmentUploadStatus.Ready : AttachmentUploadStatus.Rejected, a.Status);
        if (!accepted) Assert.Null(a.ObjectVersion);
    }

    [Fact]
    public void Support_ticket_rejected_authority_cannot_add_messages()
    {
        var owner = G(); var ticket = new SupportTicket(owner, TicketRequesterRole.Rider, "Test", "other", "hello", Now);
        Assert.Throws<UnauthorizedAccessException>(() => ticket.AddMessage(G(), false, "not authorized", Now, ticket.Version));
        Assert.Equal(1L, ticket.Version);
        Assert.Single(ticket.Messages);
    }

    [Fact]
    public void Withdrawal_rejected_transition_cannot_change_amount_or_version()
    {
        var w = new CaptainWithdrawal(G(), G(), G(), 100, 1, Now);
        Assert.Throws<InvalidOperationException>(() => w.Transition(1, WithdrawalStatus.Succeeded, Now));
        Assert.Equal((WithdrawalStatus.Pending, 1L, 100L), (w.Status, w.Version, w.AmountMinor));
    }

    [Fact]
    public void Final_payment_cannot_be_reversed_by_late_failure()
    {
        var p = PaymentOperation.Reserve(G(), G(), G(), G(), G(), PaymentKind.Tip, null, 500, Now);
        p.Confirm(PaymentStatus.Succeeded, Now);
        Assert.Throws<InvalidOperationException>(() => p.Confirm(PaymentStatus.Failed, Now.AddSeconds(1)));
        Assert.Equal((PaymentStatus.Succeeded, 2L, 500L), (p.Status, p.Version, p.AmountMinor));
    }

    [Theory]
    [InlineData(1, 3, 3333)]
    [InlineData(2, 3, 6667)]
    [InlineData(0, 0, 0)]
    public void Payment_report_rates_use_all_attempts(int succeeded, int attempts, int expected)
        => Assert.Equal(expected, OperationalMetrics.Payments(new PaymentFacts("YER", attempts, succeeded, 0, attempts-succeeded, 0, 0)));

    [Fact]
    public void Wallet_rejects_transfer_to_same_owner_at_maximum_amount()
    {
        var owner = G();
        Assert.Throws<ArgumentException>(() => WalletPosting.Create(WalletPostingKind.Transfer, G(), G(), owner, owner, long.MaxValue, Now));
    }

    [Fact]
    public void Expired_notice_cannot_publish_to_same_recipient_set()
    {
        var creator = G(); Guid[] recipients = [G(), G()];
        var n = new NoticeDraft(creator, "Test", "Body", "riders", recipients, Now);
        Assert.Throws<InvalidOperationException>(() => n.Confirm(creator, recipients, n.ExpiresAt));
        Assert.Null(n.ConfirmedAt);
    }
}
