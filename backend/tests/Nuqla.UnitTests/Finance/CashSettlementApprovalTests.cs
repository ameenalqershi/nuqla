using Nuqla.Domain.Finance;

namespace Nuqla.UnitTests.Finance;

public sealed class CashSettlementApprovalTests
{
    [Fact]
    public void Decision_requires_independent_reviewer_matching_digest_and_live_proposal()
    {
        var now=new DateTimeOffset(2026,12,16,0,0,0,TimeSpan.Zero);
        var draft=new CashSettlementDraft(Guid.NewGuid(),Guid.NewGuid(),1,now.AddDays(-1),now,now,660,83,1);
        var requester=Guid.NewGuid();var reviewer=Guid.NewGuid();var digest=new string('a',64);var key=new string('b',64);
        var proposal=new CashSettlementApproval(draft,requester,key,digest,now,TimeSpan.FromMinutes(2));
        Assert.Throws<InvalidOperationException>(()=>new CashSettlementApprovalDecision(proposal,requester,true,key,digest,now));
        Assert.Throws<InvalidOperationException>(()=>new CashSettlementApprovalDecision(proposal,reviewer,true,key,new string('c',64),now));
        Assert.Throws<InvalidOperationException>(()=>new CashSettlementApprovalDecision(proposal,reviewer,true,key,digest,proposal.ExpiresAt));
        Assert.Throws<InvalidOperationException>(()=>new CashSettlementApprovalDecision(proposal,reviewer,true,key,digest,now.AddSeconds(-1)));
        var result=new CashSettlementApprovalDecision(proposal,reviewer,true,key,digest,now.AddSeconds(1));
        Assert.Equal(proposal.Id,result.ApprovalId);Assert.Equal(draft.Id,result.SettlementId);
        Assert.Equal(reviewer,result.ReviewerId);Assert.True(result.Approved);
    }
}
