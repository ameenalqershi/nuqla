namespace Nuqla.Domain.Finance;

/// <summary>Immutable proposal to approve the exact reconciliation, not to
/// move funds. The independently recorded decision is a separate audit row.</summary>
public sealed class CashSettlementApproval
{
    private CashSettlementApproval() { }
    public Guid Id {get;private set;}
    public Guid SettlementId {get;private set;}
    public Guid RequesterId {get;private set;}
    public string RequestKeyHash {get;private set;}="";
    public string CommandDigest {get;private set;}="";
    public DateTimeOffset CreatedAt {get;private set;}
    public DateTimeOffset ExpiresAt {get;private set;}
    public long ResourceVersion {get;private set;}
    public long CommissionMinor {get;private set;}
    public Guid PolicyId {get;private set;}
    public long PolicyVersion {get;private set;}

    public CashSettlementApproval(CashSettlementDraft draft,Guid requester,string keyHash,string digest,
        DateTimeOffset now,TimeSpan lifetime)
    {
        if(requester==Guid.Empty||requester==draft.CaptainId||!IsHash(keyHash)||!IsHash(digest)||
            now<draft.CreatedAt||lifetime<TimeSpan.FromMinutes(1)||lifetime>TimeSpan.FromDays(7))
            throw new ArgumentException("Invalid settlement approval proposal.");
        Id=Guid.NewGuid();SettlementId=draft.Id;RequesterId=requester;RequestKeyHash=keyHash;
        CommandDigest=digest;CreatedAt=now;ExpiresAt=now.Add(lifetime);ResourceVersion=1;
        CommissionMinor=draft.CommissionMinor;PolicyId=draft.PolicyId;PolicyVersion=draft.PolicyVersion;
    }
    public static bool IsHash(string? value)=>value is {Length:64}&&
        value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
}

public sealed class CashSettlementApprovalDecision
{
    private CashSettlementApprovalDecision() { }
    public Guid ApprovalId {get;private set;}
    public Guid SettlementId {get;private set;}
    public Guid ReviewerId {get;private set;}
    public bool Approved {get;private set;}
    public string DecisionKeyHash {get;private set;}="";
    public string CommandDigest {get;private set;}="";
    public DateTimeOffset DecidedAt {get;private set;}

    public CashSettlementApprovalDecision(CashSettlementApproval proposal,Guid reviewer,bool approved,
        string keyHash,string digest,DateTimeOffset now)
    {
        if(reviewer==Guid.Empty||reviewer==proposal.RequesterId||
            !CashSettlementApproval.IsHash(keyHash)||digest!=proposal.CommandDigest||
            now<proposal.CreatedAt||now>=proposal.ExpiresAt)
            throw new InvalidOperationException("Invalid independent settlement review.");
        ApprovalId=proposal.Id;SettlementId=proposal.SettlementId;ReviewerId=reviewer;
        Approved=approved;DecisionKeyHash=keyHash;CommandDigest=digest;DecidedAt=now;
    }
}
