namespace Nuqla.Application.Finance;

/// <summary>Explicit reporting policy, not a payout or remittance policy.
/// Yemen civil day boundaries; net is attested gross less recorded commission.</summary>
public sealed record CashEarningsPolicy(Guid Id,long Version,int DefaultDays,TimeSpan PresenceLimit)
{
    public void Validate()
    {
        if(Id==Guid.Empty||Version<1||DefaultDays is <1 or >31||
            PresenceLimit<=TimeSpan.Zero||PresenceLimit>TimeSpan.FromHours(1))
            throw new ArgumentException("Explicit cash reporting policy required.");
    }
}
