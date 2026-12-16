using Nuqla.Domain.Finance;

namespace Nuqla.UnitTests.Finance;

public sealed class FinanceDomainTests
{
    [Fact]
    public void Earnings_preserve_exact_split_and_reject_self_approval()
    {
        var p=Guid.NewGuid();var t=Guid.NewGuid();var c=Guid.NewGuid();
        var evidence=Guid.NewGuid();var policy=Guid.NewGuid();var reviewer=Guid.NewGuid();
        var at=DateTimeOffset.UtcNow;
        var e=new CaptainEarning(p,t,c,evidence,policy,reviewer,660,83,at);
        Assert.Equal(577,e.NetMinor);
        Assert.Throws<ArgumentException>(()=>new CaptainEarning(p,t,c,evidence,policy,c,660,83,at));
        Assert.Throws<ArgumentException>(()=>new CaptainEarning(p,t,c,evidence,policy,reviewer,660,661,at));
    }
    [Fact]
    public void Withdrawal_requires_approval_and_processing_before_confirmed_outcome()
    {
        var now=DateTimeOffset.UtcNow;
        var w=new CaptainWithdrawal(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),500,10,now);
        Assert.Throws<InvalidOperationException>(()=>w.Transition(1,WithdrawalStatus.Succeeded,now));
        w.Transition(1,WithdrawalStatus.Approved,now);
        Assert.Throws<InvalidOperationException>(()=>w.Transition(1,WithdrawalStatus.Processing,now));
        w.Transition(2,WithdrawalStatus.Processing,now);
        Assert.Throws<InvalidOperationException>(()=>w.Transition(3,WithdrawalStatus.Rejected,now));
        w.Transition(3,WithdrawalStatus.Succeeded,now);
        Assert.Equal(4,w.Version);
        Assert.Throws<InvalidOperationException>(()=>w.Transition(4,WithdrawalStatus.Failed,now));
    }
}
