namespace Nuqla.Application.Trips;

/// <summary>Opt-in operational release after a captain report. GPS presence
/// at arrival and report time does NOT establish continuous presence or
/// rider absence. No penalties, fees, account sanctions or payout authority.</summary>
public sealed record ReportedNoShowPolicy(Guid Id,long Version,int MinimumWaitSeconds)
{
    public void Validate()
    {
        if(Id==Guid.Empty||Version<1||MinimumWaitSeconds is <120 or >1800)
            throw new ArgumentException("Explicit bounded no-show report policy required.");
    }
}

/// <summary>How long the code that starts a trip stays valid.</summary>
public sealed record TripStartCodePolicy(TimeSpan Lifetime);
