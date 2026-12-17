namespace Nuqla.Domain.Finance;

/// <summary>The captain paid the company the commission of one approved settlement,
/// in full. Entered once by a staff member who holds the receipt; never changed.</summary>
public sealed class CashRemittance
{
    private CashRemittance() { }
    public Guid SettlementId {get;private set;}
    public Guid CaptainId {get;private set;}
    public Guid RecordedBy {get;private set;}
    public long AmountMinor {get;private set;}
    public string Method {get;private set;}="";
    public string Reference {get;private set;}="";
    public DateTimeOffset RecordedAt {get;private set;}

    public CashRemittance(CashSettlementDraft draft,Guid recorder,string method,string reference,DateTimeOffset now)
    {
        if(recorder==Guid.Empty||recorder==draft.CaptainId||method is not ("transfer" or "wallet" or "office")||
            !IsReference(reference)||now<draft.CreatedAt)throw new ArgumentException("Invalid cash remittance.");
        SettlementId=draft.Id;CaptainId=draft.CaptainId;RecordedBy=recorder;AmountMinor=draft.CommissionMinor;
        Method=method;Reference=reference;RecordedAt=now;
    }
    public static bool IsReference(string? value)=>value is {Length:>=3 and <=60}&&value.Trim()==value&&!value.Any(char.IsControl);
}
