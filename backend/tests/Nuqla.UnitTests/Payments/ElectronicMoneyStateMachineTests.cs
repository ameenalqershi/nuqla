using Nuqla.Domain.Finance;
using Nuqla.Domain.Payments;

namespace Nuqla.UnitTests.Payments;

/// <summary>Every status of every electronic money operation against every action. An
/// operation that ended can never be reopened or ended twice, and no person approves their own request.</summary>
public sealed class ElectronicMoneyStateMachineTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    // ---------------- Payment operations (fare, tip, refund) ----------------

    [Theory]
    [InlineData(PaymentStatus.Pending, PaymentStatus.Pending, false)]
    [InlineData(PaymentStatus.Pending, PaymentStatus.Succeeded, true)]
    [InlineData(PaymentStatus.Pending, PaymentStatus.Failed, true)]
    [InlineData(PaymentStatus.Succeeded, PaymentStatus.Pending, false)]
    [InlineData(PaymentStatus.Succeeded, PaymentStatus.Succeeded, false)]
    [InlineData(PaymentStatus.Succeeded, PaymentStatus.Failed, false)]
    [InlineData(PaymentStatus.Failed, PaymentStatus.Pending, false)]
    [InlineData(PaymentStatus.Failed, PaymentStatus.Succeeded, false)]
    [InlineData(PaymentStatus.Failed, PaymentStatus.Failed, false)]
    public void A_payment_is_answered_once_and_never_changes_after(PaymentStatus from, PaymentStatus to, bool allowed)
    {
        var p = Payment();
        if (from != PaymentStatus.Pending) p.Confirm(from, Now);
        var version = p.Version;
        if (allowed)
        {
            p.Confirm(to, Now.AddSeconds(1));
            Assert.Equal((to, version + 1), (p.Status, p.Version));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => p.Confirm(to, Now.AddSeconds(1)));
            Assert.Equal((from, version), (p.Status, p.Version));
        }
    }

    [Fact]
    public void A_refund_must_point_at_its_payment_and_others_must_not()
    {
        var id = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => PaymentOperation.Reserve(id, id, id, id, id, PaymentKind.Refund, null, 1, Now));
        Assert.Throws<ArgumentException>(() => PaymentOperation.Reserve(id, id, id, id, id, PaymentKind.Refund, Guid.Empty, 1, Now));
        Assert.Throws<ArgumentException>(() => PaymentOperation.Reserve(id, id, id, id, id, PaymentKind.Fare, Guid.NewGuid(), 1, Now));
        Assert.Throws<ArgumentException>(() => PaymentOperation.Reserve(id, id, id, id, id, PaymentKind.Tip, null, 0, Now));
        Assert.Throws<ArgumentException>(() => PaymentOperation.Reserve(id, id, id, id, id, (PaymentKind)7, null, 1, Now));
        Assert.Equal(PaymentStatus.Pending, PaymentOperation.Reserve(id, id, id, id, id, PaymentKind.Refund, Guid.NewGuid(), 1, Now).Status);
    }

    [Fact]
    public void A_provider_event_must_be_final_and_carry_a_body_hash()
    {
        var id = Guid.NewGuid();
        var hash = new string('0', 64);
        Assert.Throws<ArgumentException>(() => new PaymentEventReceipt(id, id, id, hash, PaymentStatus.Pending, Now));
        Assert.Throws<ArgumentException>(() => new PaymentEventReceipt(id, id, id, hash.ToUpperInvariant() + "A", PaymentStatus.Succeeded, Now));
        Assert.Throws<ArgumentException>(() => new PaymentEventReceipt(id, id, id, new string('G', 64), PaymentStatus.Succeeded, Now));
        Assert.Throws<ArgumentException>(() => new PaymentEventReceipt(Guid.Empty, id, id, hash, PaymentStatus.Failed, Now));
        Assert.Equal(PaymentStatus.Failed, new PaymentEventReceipt(id, id, id, hash, PaymentStatus.Failed, Now).Result);
    }

    // ---------------- Top-up ----------------

    public enum TopUpAction { Submit, Succeed, Fail }

    [Theory]
    [InlineData(TopUpStatus.Quoted, TopUpAction.Submit, TopUpStatus.Pending)]
    [InlineData(TopUpStatus.Quoted, TopUpAction.Succeed, null)]
    [InlineData(TopUpStatus.Quoted, TopUpAction.Fail, null)]
    [InlineData(TopUpStatus.Pending, TopUpAction.Submit, null)]
    [InlineData(TopUpStatus.Pending, TopUpAction.Succeed, TopUpStatus.Succeeded)]
    [InlineData(TopUpStatus.Pending, TopUpAction.Fail, TopUpStatus.Failed)]
    [InlineData(TopUpStatus.Succeeded, TopUpAction.Submit, null)]
    [InlineData(TopUpStatus.Succeeded, TopUpAction.Succeed, null)]
    [InlineData(TopUpStatus.Succeeded, TopUpAction.Fail, null)]
    [InlineData(TopUpStatus.Failed, TopUpAction.Submit, null)]
    [InlineData(TopUpStatus.Failed, TopUpAction.Succeed, null)]
    [InlineData(TopUpStatus.Failed, TopUpAction.Fail, null)]
    public void A_top_up_is_paid_once_and_answered_once(TopUpStatus from, TopUpAction action, TopUpStatus? lands)
    {
        var t = TopUpAt(from);
        var before = (t.Status, t.Version, t.FailureCode);
        void Run()
        {
            if (action == TopUpAction.Submit) t.Submit(Now.AddSeconds(30));
            else t.Finish(action == TopUpAction.Fail ? "declined" : null, Now.AddSeconds(30));
        }
        if (lands is { } next)
        {
            Run();
            Assert.Equal((next, before.Version + 1), (t.Status, t.Version));
            Assert.Equal(next == TopUpStatus.Failed ? "declined" : before.FailureCode, t.FailureCode);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(Run);
            Assert.Equal(before, (t.Status, t.Version, t.FailureCode));
        }
    }

    [Fact]
    public void An_expired_top_up_quote_cannot_be_paid()
    {
        var t = new TopUp(Guid.NewGuid(), Guid.NewGuid(), 5000, Now, TimeSpan.FromMinutes(5));
        Assert.Throws<InvalidOperationException>(() => t.Submit(Now.AddMinutes(5)));
        Assert.Equal(TopUpStatus.Quoted, t.Status);
        t.Submit(Now.AddMinutes(5).AddTicks(-10));
        Assert.Equal(TopUpStatus.Pending, t.Status);
    }

    [Fact]
    public void A_top_up_needs_a_rider_a_provider_and_money()
    {
        Assert.Throws<ArgumentException>(() => new TopUp(Guid.Empty, Guid.NewGuid(), 1, Now, TimeSpan.FromMinutes(1)));
        Assert.Throws<ArgumentException>(() => new TopUp(Guid.NewGuid(), Guid.Empty, 1, Now, TimeSpan.FromMinutes(1)));
        Assert.Throws<ArgumentException>(() => new TopUp(Guid.NewGuid(), Guid.NewGuid(), 0, Now, TimeSpan.FromMinutes(1)));
        Assert.Throws<ArgumentException>(() => new TopUp(Guid.NewGuid(), Guid.NewGuid(), 1, Now, TimeSpan.Zero));
    }

    // ---------------- Transfer between wallets ----------------

    [Fact]
    public void A_transfer_quote_is_used_once_and_only_before_it_expires()
    {
        var t = new WalletTransfer(Guid.NewGuid(), Guid.NewGuid(), 1000, null, Now, TimeSpan.FromMinutes(2));
        Assert.Throws<InvalidOperationException>(() => t.Complete(Now.AddMinutes(2)));
        Assert.Null(t.CompletedAt);
        t.Complete(Now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(() => t.Complete(Now.AddMinutes(1)));
    }

    [Fact]
    public void Nobody_transfers_to_themselves_or_nothing()
    {
        var me = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => new WalletTransfer(me, me, 1, null, Now, TimeSpan.FromMinutes(1)));
        Assert.Throws<ArgumentException>(() => new WalletTransfer(me, Guid.NewGuid(), 0, null, Now, TimeSpan.FromMinutes(1)));
        Assert.Throws<ArgumentException>(() => new WalletTransfer(me, Guid.NewGuid(), 1, "", Now, TimeSpan.FromMinutes(1)));
        Assert.Throws<ArgumentException>(() => new WalletTransfer(me, Guid.NewGuid(), 1, new string('x', 201), Now, TimeSpan.FromMinutes(1)));
        Assert.Equal(200, new WalletTransfer(me, Guid.NewGuid(), 1, new string('x', 200), Now, TimeSpan.FromMinutes(1)).Notes!.Length);
    }

    // ---------------- Refund request ----------------

    public enum RefundAction { Approve, Reject, Succeed, Fail }

    [Theory]
    [InlineData(RefundStatus.Pending, RefundAction.Approve, RefundStatus.Approved)]
    [InlineData(RefundStatus.Pending, RefundAction.Reject, RefundStatus.Rejected)]
    [InlineData(RefundStatus.Pending, RefundAction.Succeed, null)]
    [InlineData(RefundStatus.Pending, RefundAction.Fail, null)]
    [InlineData(RefundStatus.Approved, RefundAction.Approve, null)]
    [InlineData(RefundStatus.Approved, RefundAction.Reject, null)]
    [InlineData(RefundStatus.Approved, RefundAction.Succeed, RefundStatus.Succeeded)]
    [InlineData(RefundStatus.Approved, RefundAction.Fail, RefundStatus.Failed)]
    [InlineData(RefundStatus.Rejected, RefundAction.Approve, null)]
    [InlineData(RefundStatus.Rejected, RefundAction.Succeed, null)]
    [InlineData(RefundStatus.Succeeded, RefundAction.Approve, null)]
    [InlineData(RefundStatus.Succeeded, RefundAction.Fail, null)]
    [InlineData(RefundStatus.Failed, RefundAction.Succeed, null)]
    [InlineData(RefundStatus.Failed, RefundAction.Reject, null)]
    public void A_refund_is_decided_then_paid_and_never_reopened(RefundStatus from, RefundAction action, RefundStatus? lands)
    {
        var requester = Guid.NewGuid();
        var r = RefundAt(from, requester);
        var before = (r.Status, r.Version, r.DecidedBy);
        void Run()
        {
            if (action is RefundAction.Approve or RefundAction.Reject) r.Decide(Guid.NewGuid(), action == RefundAction.Approve, Now.AddMinutes(9));
            else r.Finish(action == RefundAction.Succeed, Now.AddMinutes(9));
        }
        if (lands is { } next)
        {
            Run();
            Assert.Equal((next, before.Version + 1), (r.Status, r.Version));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(Run);
            Assert.Equal(before, (r.Status, r.Version, r.DecidedBy));
        }
    }

    [Fact]
    public void The_person_who_asked_for_a_refund_cannot_decide_it()
    {
        var requester = Guid.NewGuid();
        var r = RefundAt(RefundStatus.Pending, requester);
        Assert.Throws<InvalidOperationException>(() => r.Decide(requester, true, Now));
        Assert.Throws<InvalidOperationException>(() => r.Decide(Guid.Empty, true, Now));
        Assert.Equal(RefundStatus.Pending, r.Status);
        Assert.Null(r.DecidedBy);
    }

    [Fact]
    public void A_refund_needs_a_paid_fare_or_tip_and_never_exceeds_it()
    {
        var staff = Guid.NewGuid();
        var paid = Payment(amount: 1000);
        paid.Confirm(PaymentStatus.Succeeded, Now);
        Assert.Throws<ArgumentException>(() => new RefundRequest(paid, 1001, "duplicate", false, staff, Now));
        Assert.Throws<ArgumentException>(() => new RefundRequest(paid, 0, "duplicate", false, staff, Now));
        Assert.Throws<ArgumentException>(() => new RefundRequest(paid, 10, "because", false, staff, Now));
        Assert.Throws<ArgumentException>(() => new RefundRequest(paid, 10, "duplicate", false, Guid.Empty, Now));
        Assert.Equal(1000, new RefundRequest(paid, 1000, "wrong_amount", true, staff, Now).AmountMinor);

        var waiting = Payment();
        Assert.Throws<ArgumentException>(() => new RefundRequest(waiting, 1, "duplicate", false, staff, Now));
        var failed = Payment();
        failed.Confirm(PaymentStatus.Failed, Now);
        Assert.Throws<ArgumentException>(() => new RefundRequest(failed, 1, "duplicate", false, staff, Now));
        var refund = PaymentOperation.Reserve(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            PaymentKind.Refund, paid.Id, 500, Now);
        refund.Confirm(PaymentStatus.Succeeded, Now);
        Assert.Throws<ArgumentException>(() => new RefundRequest(refund, 1, "duplicate", false, staff, Now));
    }

    // ---------------- Captain payout request ----------------

    public enum PayoutAction { Approve, Reject, Succeed, Fail }

    [Theory]
    [InlineData(PayoutStatus.Pending, PayoutAction.Approve, PayoutStatus.Processing)]
    [InlineData(PayoutStatus.Pending, PayoutAction.Reject, PayoutStatus.Rejected)]
    [InlineData(PayoutStatus.Pending, PayoutAction.Succeed, null)]
    [InlineData(PayoutStatus.Pending, PayoutAction.Fail, null)]
    [InlineData(PayoutStatus.Processing, PayoutAction.Approve, null)]
    [InlineData(PayoutStatus.Processing, PayoutAction.Reject, null)]
    [InlineData(PayoutStatus.Processing, PayoutAction.Succeed, PayoutStatus.Succeeded)]
    [InlineData(PayoutStatus.Processing, PayoutAction.Fail, PayoutStatus.Failed)]
    [InlineData(PayoutStatus.Rejected, PayoutAction.Approve, null)]
    [InlineData(PayoutStatus.Rejected, PayoutAction.Succeed, null)]
    [InlineData(PayoutStatus.Succeeded, PayoutAction.Fail, null)]
    [InlineData(PayoutStatus.Succeeded, PayoutAction.Approve, null)]
    [InlineData(PayoutStatus.Failed, PayoutAction.Succeed, null)]
    [InlineData(PayoutStatus.Failed, PayoutAction.Approve, null)]
    public void A_withdrawal_is_decided_then_paid_and_never_reopened(PayoutStatus from, PayoutAction action, PayoutStatus? lands)
    {
        var p = PayoutAt(from);
        var before = (p.Status, p.Version, p.ReasonCode, p.DecidedBy);
        void Run()
        {
            switch (action)
            {
                case PayoutAction.Approve: p.Decide(Guid.NewGuid(), true, null, Now.AddMinutes(9)); break;
                case PayoutAction.Reject: p.Decide(Guid.NewGuid(), false, "account_mismatch", Now.AddMinutes(9)); break;
                default: p.Finish(action == PayoutAction.Fail ? "provider_declined" : null, Now.AddMinutes(9)); break;
            }
        }
        if (lands is { } next)
        {
            Run();
            Assert.Equal((next, before.Version + 1), (p.Status, p.Version));
            Assert.Equal(next is PayoutStatus.Rejected or PayoutStatus.Failed, p.ReasonCode is not null);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(Run);
            Assert.Equal(before, (p.Status, p.Version, p.ReasonCode, p.DecidedBy));
        }
    }

    [Fact]
    public void A_captain_cannot_approve_their_own_withdrawal_and_a_refusal_needs_a_reason()
    {
        var p = PayoutAt(PayoutStatus.Pending);
        Assert.Throws<InvalidOperationException>(() => p.Decide(p.CaptainId, true, null, Now));
        Assert.Throws<InvalidOperationException>(() => p.Decide(Guid.Empty, true, null, Now));
        Assert.Throws<InvalidOperationException>(() => p.Decide(Guid.NewGuid(), false, null, Now));
        Assert.Throws<InvalidOperationException>(() => p.Decide(Guid.NewGuid(), false, "  ", Now));
        Assert.Equal(PayoutStatus.Pending, p.Status);
    }

    [Fact]
    public void A_withdrawal_keeps_the_account_it_was_made_to_even_after_the_captain_changes_it()
    {
        var account = new PayoutAccount(Guid.NewGuid(), Guid.NewGuid(), "+967771234567", Now);
        var p = new PayoutRequest(account, 2000, Now);
        var provider = account.ProviderId;
        account.Change(Guid.NewGuid(), "+967779999999");
        Assert.Equal("•••• 567", p.MaskedAccount);
        Assert.Equal(provider, p.ProviderId);
        Assert.Equal("•••• 999", account.Masked);
        Assert.Throws<ArgumentException>(() => new PayoutRequest(account, 0, Now));
    }

    [Fact]
    public void A_payout_account_needs_a_full_number_and_forgets_it_on_erasure()
    {
        Assert.Throws<ArgumentException>(() => new PayoutAccount(Guid.NewGuid(), Guid.NewGuid(), "777123456", Now));
        Assert.Throws<ArgumentException>(() => new PayoutAccount(Guid.Empty, Guid.NewGuid(), "+967771234567", Now));
        var a = new PayoutAccount(Guid.NewGuid(), Guid.NewGuid(), "+967771234567", Now);
        var version = a.Version;
        a.Erase();
        Assert.Equal("", a.Phone);
        Assert.Equal("", a.Masked);
        Assert.Equal(version + 1, a.Version);
    }

    // ---------------- Older captain withdrawal record ----------------

    [Theory]
    [InlineData(WithdrawalStatus.Pending, new[] { WithdrawalStatus.Approved, WithdrawalStatus.Rejected })]
    [InlineData(WithdrawalStatus.Approved, new[] { WithdrawalStatus.Processing, WithdrawalStatus.Rejected })]
    [InlineData(WithdrawalStatus.Processing, new[] { WithdrawalStatus.Succeeded, WithdrawalStatus.Failed })]
    [InlineData(WithdrawalStatus.Succeeded, new WithdrawalStatus[0])]
    [InlineData(WithdrawalStatus.Rejected, new WithdrawalStatus[0])]
    [InlineData(WithdrawalStatus.Failed, new WithdrawalStatus[0])]
    public void Captain_withdrawal_moves_only_forward(WithdrawalStatus from, WithdrawalStatus[] allowed)
    {
        foreach (var next in Enum.GetValues<WithdrawalStatus>())
        {
            var w = WithdrawalAt(from);
            var version = w.Version;
            if (allowed.Contains(next))
            {
                w.Transition(version, next, Now.AddHours(1));
                Assert.Equal((next, version + 1), (w.Status, w.Version));
            }
            else
            {
                Assert.Throws<InvalidOperationException>(() => w.Transition(version, next, Now.AddHours(1)));
                Assert.Equal((from, version), (w.Status, w.Version));
            }
        }
        var stale = WithdrawalAt(from);
        foreach (var next in allowed)
            Assert.Throws<InvalidOperationException>(() => stale.Transition(stale.Version - 1, next, Now.AddHours(1)));
        foreach (var next in allowed)
            Assert.Throws<InvalidOperationException>(() => stale.Transition(stale.Version, next, Now.AddHours(-1)));
    }

    [Fact]
    public void A_withdrawal_fee_is_less_than_the_amount()
    {
        Assert.Throws<ArgumentException>(() => new CaptainWithdrawal(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 100, 100, Now));
        Assert.Throws<ArgumentException>(() => new CaptainWithdrawal(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 100, -1, Now));
        Assert.Equal(99, new CaptainWithdrawal(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 100, 99, Now).FeeMinor);
    }

    // ---------------- Provider reconciliation and settings ----------------

    [Fact]
    public void Only_a_matching_provider_record_is_approved_and_only_once()
    {
        var staff = Guid.NewGuid();
        var mismatch = new ProviderRecord(Guid.NewGuid(), Guid.NewGuid(), "ref-1", 1000, 999, Now);
        Assert.False(mismatch.Matched);
        Assert.Throws<InvalidOperationException>(() => mismatch.Approve(staff, Now));
        Assert.Null(mismatch.ApprovedAt);
        var match = new ProviderRecord(Guid.NewGuid(), Guid.NewGuid(), "ref-2", 1000, 1000, Now);
        Assert.Throws<InvalidOperationException>(() => match.Approve(Guid.Empty, Now));
        match.Approve(staff, Now);
        Assert.Equal(staff, match.ApprovedBy);
        Assert.Throws<InvalidOperationException>(() => match.Approve(Guid.NewGuid(), Now));
        Assert.Equal(staff, match.ApprovedBy);
    }

    [Theory]
    [InlineData("", 1, 1)]
    [InlineData("   ", 1, 1)]
    [InlineData("ref", 0, 1)]
    [InlineData("ref", 1, -1)]
    public void A_provider_record_needs_a_reference_and_real_amounts(string reference, long ours, long theirs)
    {
        Assert.Throws<ArgumentException>(() => new ProviderRecord(Guid.NewGuid(), Guid.NewGuid(), reference, ours, theirs, Now));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(500, true)]
    [InlineData(1000, true)]
    [InlineData(2000, true)]
    [InlineData(3000, true)]
    [InlineData(250, false)]
    [InlineData(-500, false)]
    [InlineData(10000, false)]
    public void An_automatic_tip_is_one_of_the_offered_shares(int basisPoints, bool allowed)
    {
        var tip = new AutoTip(Guid.NewGuid());
        if (allowed) { tip.Set(basisPoints); Assert.Equal(basisPoints, tip.BasisPoints); }
        else { Assert.Throws<ArgumentException>(() => tip.Set(basisPoints)); Assert.Equal(0, tip.BasisPoints); }
    }

    // ---------------- Helpers: reach each status through the real commands ----------------

    private static PaymentOperation Payment(long amount = 1000) => PaymentOperation.Reserve(Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), PaymentKind.Fare, null, amount, Now);

    private static TopUp TopUpAt(TopUpStatus status)
    {
        var t = new TopUp(Guid.NewGuid(), Guid.NewGuid(), 5000, Now, TimeSpan.FromMinutes(5));
        if (status == TopUpStatus.Quoted) return t;
        t.Submit(Now.AddSeconds(10));
        if (status != TopUpStatus.Pending) t.Finish(status == TopUpStatus.Failed ? "insufficient_funds" : null, Now.AddSeconds(20));
        return t;
    }

    private static RefundRequest RefundAt(RefundStatus status, Guid requester)
    {
        var paid = Payment();
        paid.Confirm(PaymentStatus.Succeeded, Now);
        var r = new RefundRequest(paid, 500, "service", false, requester, Now);
        if (status == RefundStatus.Pending) return r;
        r.Decide(Guid.NewGuid(), status != RefundStatus.Rejected, Now.AddMinutes(1));
        if (status is RefundStatus.Succeeded or RefundStatus.Failed) r.Finish(status == RefundStatus.Succeeded, Now.AddMinutes(2));
        return r;
    }

    private static PayoutRequest PayoutAt(PayoutStatus status)
    {
        var p = new PayoutRequest(new PayoutAccount(Guid.NewGuid(), Guid.NewGuid(), "+967771234567", Now), 2000, Now);
        if (status == PayoutStatus.Pending) return p;
        p.Decide(Guid.NewGuid(), status != PayoutStatus.Rejected, status == PayoutStatus.Rejected ? "account_mismatch" : null, Now.AddMinutes(1));
        if (status is PayoutStatus.Succeeded or PayoutStatus.Failed) p.Finish(status == PayoutStatus.Failed ? "provider_declined" : null, Now.AddMinutes(2));
        return p;
    }

    private static CaptainWithdrawal WithdrawalAt(WithdrawalStatus status)
    {
        var w = new CaptainWithdrawal(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 500, 10, Now);
        WithdrawalStatus[] path = status switch
        {
            WithdrawalStatus.Pending => [],
            WithdrawalStatus.Approved => [WithdrawalStatus.Approved],
            WithdrawalStatus.Processing => [WithdrawalStatus.Approved, WithdrawalStatus.Processing],
            WithdrawalStatus.Succeeded => [WithdrawalStatus.Approved, WithdrawalStatus.Processing, WithdrawalStatus.Succeeded],
            WithdrawalStatus.Failed => [WithdrawalStatus.Approved, WithdrawalStatus.Processing, WithdrawalStatus.Failed],
            WithdrawalStatus.Rejected => [WithdrawalStatus.Rejected],
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };
        foreach (var next in path) w.Transition(w.Version, next, Now.AddMinutes(1));
        return w;
    }
}
