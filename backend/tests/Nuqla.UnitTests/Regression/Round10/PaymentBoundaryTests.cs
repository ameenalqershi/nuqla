using Nuqla.Domain.Payments;

namespace Nuqla.UnitTests.Regression.Round10;

public sealed class PaymentBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();
    private static PayoutRequest Payout() => new(new PayoutAccount(G(), G(), "+967771234567", Now), 100, Now);
    private static TopUp Top() => new(G(), G(), 100, Now, TimeSpan.FromMinutes(1));

    // Internal evidence is still destined for persisted text.
    [Theory]
    [InlineData("\0")]
    [InlineData("provider\0error")]
    public void InvalidTopUpFailureEvidenceCannotFinalizePayment(string failure)
    {
        var top = Top(); top.Submit(Now);
        Assert.ThrowsAny<ArgumentException>(() => top.Finish(failure, Now));
        Assert.Equal(TopUpStatus.Pending, top.Status);
        Assert.Equal(2L, top.Version);
        Assert.Null(top.FailureCode);
    }

    [Theory]
    [InlineData("\0")]
    [InlineData("provider\0error")]
    public void InvalidPayoutFailureEvidenceCannotFinalizeWithdrawal(string failure)
    {
        var payout = Payout(); payout.Decide(G(), true, null, Now);
        Assert.ThrowsAny<ArgumentException>(() => payout.Finish(failure, Now));
        Assert.Equal(PayoutStatus.Processing, payout.Status);
        Assert.Equal(2L, payout.Version);
        Assert.Null(payout.ReasonCode);
    }

    [Theory]
    [InlineData("\0")]
    [InlineData("reason\0suffix")]
    public void InvalidRejectionReasonCannotChangePayoutState(string reason)
    {
        var payout = Payout();
        Assert.ThrowsAny<ArgumentException>(() => payout.Decide(G(), false, reason, Now));
        Assert.Equal(PayoutStatus.Pending, payout.Status);
        Assert.Equal(1L, payout.Version);
        Assert.Null(payout.DecidedBy);
    }

    [Fact]
    public void PayoutCannotBeCreatedBeforeItsAccountExists()
    {
        var account = new PayoutAccount(G(), G(), "+967771234567", Now);
        Assert.ThrowsAny<ArgumentException>(() => new PayoutRequest(account, 100, Now.AddSeconds(-1)));
    }

    [Fact]
    public void EmptyProviderIdentityCannotCreateSwitch()
    {
        Assert.ThrowsAny<ArgumentException>(() => new ProviderSwitch(Guid.Empty));
    }

    [Fact]
    public void EmptyRiderIdentityCannotCreateAutoTip()
    {
        Assert.ThrowsAny<ArgumentException>(() => new AutoTip(Guid.Empty));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10001)]
    [InlineData(2500)]
    public void InvalidTipPercentageLeavesPreferenceUnchanged(int invalid)
    {
        var tip = new AutoTip(G()); tip.Set(500);
        Assert.Throws<ArgumentException>(() => tip.Set(invalid));
        Assert.Equal(500, tip.BasisPoints);
    }

    [Fact]
    public void WithdrawalSnapshotSurvivesLaterAccountChange()
    {
        var provider = G();
        var account = new PayoutAccount(G(), provider, "+967771234567", Now);
        var payout = new PayoutRequest(account, 100, Now);
        var mask = payout.MaskedAccount;
        account.Change(G(), "+967771234568");
        Assert.Equal(provider, payout.ProviderId);
        Assert.Equal(mask, payout.MaskedAccount);
    }

    [Fact]
    public void FinishedPaymentCannotChangeToContradictoryOutcome()
    {
        var top = Top(); top.Submit(Now); top.Finish(null, Now);
        Assert.Throws<InvalidOperationException>(() => top.Finish("failed", Now));
        Assert.Equal(TopUpStatus.Succeeded, top.Status);
        Assert.Equal(3L, top.Version);
    }
}
