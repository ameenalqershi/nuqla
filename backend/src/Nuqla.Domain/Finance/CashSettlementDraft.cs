namespace Nuqla.Domain.Finance;

/// <summary>Immutable cash reconciliation proposal. This is not a payable
/// or remittance. Status is deliberately pending until independently approved
/// settlement execution is qualified.</summary>
public sealed class CashSettlementDraft
{
    private CashSettlementDraft() { }
    public Guid Id {get;private set;}
    public Guid CaptainId {get;private set;}
    public Guid PolicyId {get;private set;}
    public long PolicyVersion {get;private set;}
    public DateTimeOffset PeriodFrom {get;private set;}
    public DateTimeOffset PeriodTo {get;private set;}
    public DateTimeOffset CreatedAt {get;private set;}
    public long GrossMinor {get;private set;}
    public long CommissionMinor {get;private set;}
    public long NetMinor {get;private set;}
    /// <summary>Coupon discounts the captain did not collect from riders. The company bears them.</summary>
    public long DiscountMinor {get;private set;}
    /// <summary>The weekly goal reward, earned when the week's trips reached the goal.</summary>
    public long BonusMinor {get;private set;}
    /// <summary>What the captain owes the company; negative when the company owes the captain.
    /// The constructor proves it fits, so it is never computed with a wrapped sign.</summary>
    public long DueMinor=>checked(CommissionMinor-DiscountMinor-BonusMinor);
    public int TripCount {get;private set;}

    public CashSettlementDraft(Guid captain,Guid policy,long policyVersion,DateTimeOffset from,DateTimeOffset to,
        DateTimeOffset now,long gross,long commission,int count,long discount=0,long bonus=0)
    {
        // The times as PostgreSQL keeps them: a period shorter than it can tell apart is empty once stored.
        from=Stored(from);to=Stored(to);now=Stored(now);
        if(captain==Guid.Empty||policy==Guid.Empty||policyVersion<1||from>=to||to>now||
            to-from>TimeSpan.FromDays(31)||gross<=0||commission<0||commission>gross||discount<0||discount>gross||bonus<0||count is <1 or >10000)
            throw new ArgumentException("Explicit closed cash settlement period and valid totals required.");
        // Neither side may owe more than a long can hold; a wrapped amount would reverse who pays whom.
        // What the company owes is shown and paid as the amount's negation, which long.MinValue does not have.
        var due=(System.Numerics.BigInteger)commission-discount-bonus;
        if(due<-long.MaxValue||due>long.MaxValue)
            throw new ArgumentException("The settlement amount is out of range.");
        Id=Guid.NewGuid();CaptainId=captain;PolicyId=policy;PolicyVersion=policyVersion;
        PeriodFrom=from;PeriodTo=to;CreatedAt=now;GrossMinor=gross;CommissionMinor=commission;
        NetMinor=gross-commission;DiscountMinor=discount;BonusMinor=bonus;TripCount=count;
    }
    internal static DateTimeOffset Stored(DateTimeOffset at)=>new(at.UtcTicks-at.UtcTicks%10,TimeSpan.Zero);
}

public sealed class CashSettlementLine
{
    private CashSettlementLine() { }
    public Guid TripId {get;private set;}
    public Guid SettlementId {get;private set;}
    public Guid CaptainId {get;private set;}
    public long GrossMinor {get;private set;}
    public long CommissionMinor {get;private set;}
    public long DiscountMinor {get;private set;}
    public DateTimeOffset ConfirmedAt {get;private set;}

    public CashSettlementLine(CashSettlementDraft draft,Guid trip,Guid captain,long gross,long commission,DateTimeOffset at,long discount=0)
    {
        ArgumentNullException.ThrowIfNull(draft);
        at=CashSettlementDraft.Stored(at);
        if(trip==Guid.Empty||captain!=draft.CaptainId||gross<=0||commission<0||commission>gross||discount<0||discount>gross||
            at<draft.PeriodFrom||at>=draft.PeriodTo)
            throw new ArgumentException("Settlement line must belong to the closed cash period.");
        // The totals are the sums of the lines, and no line is negative, so none can exceed its total.
        if(gross>draft.GrossMinor||commission>draft.CommissionMinor||discount>draft.DiscountMinor)
            throw new ArgumentException("A settlement line cannot exceed the settlement's totals.");
        TripId=trip;SettlementId=draft.Id;CaptainId=captain;GrossMinor=gross;CommissionMinor=commission;DiscountMinor=discount;ConfirmedAt=at;
    }
}
