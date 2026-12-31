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

/// <summary>The settlement week: seven local days that begin at midnight.</summary>
public sealed record CashSettlementWeek(TimeZoneInfo Zone,DayOfWeek Starts)
{
    public DateTimeOffset StartOf(DateTimeOffset at)
    {
        var day=TimeZoneInfo.ConvertTime(at,Zone).Date;
        day=day.AddDays(-(((int)day.DayOfWeek-(int)Starts+7)%7));
        return new DateTimeOffset(day,Zone.GetUtcOffset(day)).ToUniversalTime();
    }
}

/// <summary>The reward a captain earns by completing this many cash trips in one settlement
/// week. It is deducted from that week's commission, so no separate payment is needed.</summary>
public sealed record CashWeeklyGoal(int Trips,long RewardMinor,CashSettlementWeek Week)
{
    public const int MaximumTrips=10_000;
    public const long MaximumRewardMinor=100_000_000;
    // Checked for a new goal and for a changed copy: no goal that everyone meets and no reward that takes money.
    private readonly int trips=ValidTrips(Trips);
    private readonly long reward=ValidReward(RewardMinor);
    private readonly CashSettlementWeek week=Week??throw new ArgumentNullException(nameof(Week));
    public int Trips{get=>trips;init=>trips=ValidTrips(value);}
    public long RewardMinor{get=>reward;init=>reward=ValidReward(value);}
    public CashSettlementWeek Week{get=>week;init=>week=value??throw new ArgumentNullException(nameof(Week));}
    private static int ValidTrips(int value)=>value is >=1 and <=MaximumTrips?value
        :throw new ArgumentOutOfRangeException(nameof(Trips),"A weekly goal needs 1 to 10000 trips.");
    private static long ValidReward(long value)=>value is >=1 and <=MaximumRewardMinor?value
        :throw new ArgumentOutOfRangeException(nameof(RewardMinor),"A weekly goal needs a positive reward within the limit.");

    public (DateTimeOffset From,DateTimeOffset To) Period(DateTimeOffset at)
    {
        var from=Week.StartOf(at);
        return(from,Week.StartOf(from.AddDays(8)));
    }
    /// <summary>Only a whole settlement week can earn the reward.</summary>
    public long Earned(DateTimeOffset from,DateTimeOffset to,int trips)=>trips>=Trips&&Period(from)==(from,to)?RewardMinor:0;

    /// <returns>Null when no goal is entered. A half-entered goal is refused.</returns>
    public static CashWeeklyGoal? Read(string? trips,string? reward,CashSettlementWeek week)
    {
        if(string.IsNullOrWhiteSpace(trips)&&string.IsNullOrWhiteSpace(reward))return null;
        if(!int.TryParse(trips,out var count)||count is <1 or >MaximumTrips||!long.TryParse(reward,out var minor)||minor is <1 or >MaximumRewardMinor)
            throw new InvalidOperationException("CashFinance:WeeklyGoal needs both Trips (1 to 10000) and RewardMinor.");
        return new(count,minor,week);
    }
}
