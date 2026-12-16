namespace Nuqla.Application.Dispatch;

/// <summary>Explicit bounded dispatch sweep. This is an advisory fan-out
/// policy, not dynamic pricing or a ranking algorithm. A candidate can receive an explicitly bounded number of
/// replacements for an unexpired offer invalidated by duty revision.</summary>
public sealed record DispatchBatchPolicy(DispatchIssuancePolicy Issuance,int MaximumOffersPerRevision,int MaximumRenewalsPerCaptain=0)
{
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Issuance);
        Issuance.Validate();
        if(MaximumOffersPerRevision is <1 or >100 || MaximumRenewalsPerCaptain is <0 or >3 || Issuance.OfferLifetime>TimeSpan.FromMinutes(5) ||
            Issuance.PresenceLimit>TimeSpan.FromHours(1))
            throw new ArgumentException("Explicit bounded dispatch batch policy required.");
    }
}
