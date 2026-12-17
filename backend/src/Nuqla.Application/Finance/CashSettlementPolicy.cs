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
