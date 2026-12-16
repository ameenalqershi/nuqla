namespace Nuqla.Application.Finance;

/// <summary>Explicit authorization to prepare reconciliation drafts only.
/// Does not authorize commission collection, remittance or payment.</summary>
public sealed record CashSettlementPolicy(Guid Id,long Version,int MaximumTrips)
{
    public void Validate()
    {
        if(Id==Guid.Empty||Version<1||MaximumTrips is <1 or >10000)
            throw new ArgumentException("Explicit draft settlement policy required.");
    }
}
