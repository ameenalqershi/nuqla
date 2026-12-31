using Nuqla.Domain.Payments;

namespace Nuqla.UnitTests.Payments;

/// <summary>What a payment records about its end can always be stored, and nothing is recorded for nobody.</summary>
public sealed class PaymentBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static PayoutAccount Account() => new(Guid.NewGuid(), Guid.NewGuid(), "+967771234567", Now);
    public static TheoryData<int> Unusable => [0, 1, 2, 3, 4];
    private static string Text(int i) => new[] { "\0", "provider\0error", "x" + (char)0xD800, " ", new string('x', 61) }[i];

    [Theory]
    [MemberData(nameof(Unusable))]
    public void AnUnusableReasonChangesNothing(int text)
    {
        var top = new TopUp(Guid.NewGuid(), Guid.NewGuid(), 100, Now, TimeSpan.FromMinutes(1)); top.Submit(Now);
        Assert.Throws<ArgumentException>(() => top.Finish(Text(text), Now));
        Assert.Equal((TopUpStatus.Pending, 2L, null), (top.Status, top.Version, top.FailureCode));

        var payout = new PayoutRequest(Account(), 100, Now);
        Assert.ThrowsAny<Exception>(() => payout.Decide(Guid.NewGuid(), false, Text(text), Now));
        Assert.Equal((PayoutStatus.Pending, 1L, (Guid?)null), (payout.Status, payout.Version, payout.DecidedBy));
        payout.Decide(Guid.NewGuid(), true, null, Now);
        Assert.Throws<ArgumentException>(() => payout.Finish(Text(text), Now));
        Assert.Equal((PayoutStatus.Processing, 2L, null), (payout.Status, payout.Version, payout.ReasonCode));
        Assert.Equal("declined", ProviderFailure.Of(Text(text)));
    }

    [Fact]
    public void AUsableReasonIsKept()
    {
        var payout = new PayoutRequest(Account(), 100, Now);
        payout.Decide(Guid.NewGuid(), false, new string('x', 60), Now);
        Assert.Equal(new string('x', 60), payout.ReasonCode);
        Assert.Equal("insufficient_funds", ProviderFailure.Of("insufficient_funds"));
        Assert.Equal("declined", ProviderFailure.Of(null));
    }

    [Fact]
    public void AWithdrawalNeverPrecedesItsAccount()
    {
        var account = Account();
        Assert.Throws<ArgumentException>(() => new PayoutRequest(account, 100, Now.AddTicks(-10)));
        Assert.Equal(Now, new PayoutRequest(account, 100, Now).CreatedAt);
    }

    [Fact]
    public void ASwitchAndATipBelongToSomeone()
    {
        Assert.Throws<ArgumentException>(() => new ProviderSwitch(Guid.Empty));
        Assert.Throws<ArgumentException>(() => new AutoTip(Guid.Empty));
    }
}
