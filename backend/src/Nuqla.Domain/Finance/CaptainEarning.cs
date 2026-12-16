namespace Nuqla.Domain.Finance;

/// <summary>Immutable payable credit, separate from wallet funds and estimated
/// fares. Only a reconciled, final external fare collection can produce it.</summary>
public sealed class CaptainEarning
{
    private CaptainEarning() { }
    public Guid Id { get; private set; }
    public Guid PaymentId { get; private set; }
    public Guid TripId { get; private set; }
    public Guid CaptainId { get; private set; }
    public Guid EvidenceId { get; private set; }
    public Guid PolicyId { get; private set; }
    public Guid RecordedBy { get; private set; }
    public long GrossMinor { get; private set; }
    public long CommissionMinor { get; private set; }
    public long NetMinor { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }

    public CaptainEarning(Guid payment,Guid trip,Guid captain,Guid evidence,Guid policy,
        Guid reviewer,long gross,long commission,DateTimeOffset now)
    {
        if(new[]{payment,trip,captain,evidence,policy,reviewer}.Any(x=>x==Guid.Empty) ||
            reviewer==captain || gross<=0 || commission<0 || commission>gross)
            throw new ArgumentException("Invalid final earnings credit.");
        Id=Guid.NewGuid();PaymentId=payment;TripId=trip;CaptainId=captain;
        EvidenceId=evidence;PolicyId=policy;RecordedBy=reviewer;
        GrossMinor=gross;CommissionMinor=commission;NetMinor=gross-commission;RecordedAt=now;
    }
}

public enum WithdrawalStatus { Pending, Approved, Processing, Succeeded, Rejected, Failed }

public sealed class CaptainWithdrawal
{
    private CaptainWithdrawal() { }
    public Guid Id { get; private set; }
    public Guid ReferenceId { get; private set; }
    public Guid CaptainId { get; private set; }
    public Guid PayoutMethodId { get; private set; }
    public long AmountMinor { get; private set; }
    public long FeeMinor { get; private set; }
    public WithdrawalStatus Status { get; private set; }
    public long Version { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public CaptainWithdrawal(Guid reference,Guid captain,Guid method,long amount,long fee,DateTimeOffset now)
    {
        if(new[]{reference,captain,method}.Any(x=>x==Guid.Empty) || amount<=0 || fee<0 || fee>=amount)
            throw new ArgumentException("Invalid withdrawal reservation.");
        Id=Guid.NewGuid();ReferenceId=reference;CaptainId=captain;PayoutMethodId=method;
        AmountMinor=amount;FeeMinor=fee;Status=WithdrawalStatus.Pending;Version=1;UpdatedAt=now;
    }

    public void Transition(long version,WithdrawalStatus next,DateTimeOffset now)
    {
        var valid=(Status,next) switch
        {
            (WithdrawalStatus.Pending,WithdrawalStatus.Approved or WithdrawalStatus.Rejected)=>true,
            (WithdrawalStatus.Approved,WithdrawalStatus.Processing or WithdrawalStatus.Rejected)=>true,
            (WithdrawalStatus.Processing,WithdrawalStatus.Succeeded or WithdrawalStatus.Failed)=>true,
            _=>false
        };
        if(Version!=version || !valid || now<UpdatedAt) throw new InvalidOperationException("Invalid payout transition.");
        Version=checked(Version+1);Status=next;UpdatedAt=now;
    }
}

/// <summary>Append-only history including the independent approval and actual
/// provider dispatch/outcome evidence. No account numbers or secrets stored.</summary>
public sealed class WithdrawalAudit
{
    private WithdrawalAudit() { }
    public Guid WithdrawalId { get; private set; }
    public long Version { get; private set; }
    public Guid EvidenceId { get; private set; }
    public Guid ActorId { get; private set; }
    public WithdrawalStatus Status { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public WithdrawalAudit(CaptainWithdrawal withdrawal,Guid evidence,Guid actor)
    {
        if(evidence==Guid.Empty || actor==Guid.Empty) throw new ArgumentException("Invalid audit evidence.");
        WithdrawalId=withdrawal.Id;Version=withdrawal.Version;Status=withdrawal.Status;
        OccurredAt=withdrawal.UpdatedAt;EvidenceId=evidence;ActorId=actor;
    }
}
