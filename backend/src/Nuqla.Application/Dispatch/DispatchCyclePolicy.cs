namespace Nuqla.Application.Dispatch;

/// <summary>Explicit bounded scheduler cadence and work budget. Never creates
/// or cancels a trip, and never extends the underlying offer lifetime.</summary>
public sealed record DispatchCyclePolicy(TimeSpan Interval,TimeSpan TickBudget,int MaximumStepsPerTick)
{
    public void Validate()
    {
        if(Interval<TimeSpan.FromSeconds(1)||Interval>TimeSpan.FromMinutes(5)||
            TickBudget<TimeSpan.FromMilliseconds(100)||TickBudget>Interval||
            MaximumStepsPerTick is <1 or >100)
            throw new ArgumentException("Explicit bounded dispatch scheduling policy required.");
    }
}
