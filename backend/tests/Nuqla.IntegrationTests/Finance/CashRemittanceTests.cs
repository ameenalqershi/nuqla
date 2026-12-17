using Nuqla.Application.Finance;
using Nuqla.Domain.Finance;

namespace Nuqla.IntegrationTests.Finance;

public sealed class CashRemittanceTests
{
    private static readonly CashSettlementWeek Week=new(TimeZoneInfo.FindSystemTimeZoneById("Asia/Aden"),DayOfWeek.Saturday);

    [Theory]
    // Sana'a is three hours ahead, so its Saturday begins on Friday at 21:00 UTC.
    [InlineData("2026-12-11T21:00:00Z","2026-12-11T21:00:00Z")]
    [InlineData("2026-12-11T20:59:59Z","2026-12-04T21:00:00Z")]
    [InlineData("2026-12-17T10:00:00Z","2026-12-11T21:00:00Z")]
    [InlineData("2027-01-01T09:00:00Z","2026-12-25T21:00:00Z")]
    public void A_week_begins_at_local_midnight(string at,string start)=>
        Assert.Equal(DateTimeOffset.Parse(start),Week.StartOf(DateTimeOffset.Parse(at)));

    [Theory]
    [InlineData("TRX-1",true)]
    [InlineData("12",false)]
    [InlineData(" 123",false)]
    [InlineData("12\n34",false)]
    [InlineData(null,false)]
    public void A_reference_must_be_readable(string? value,bool valid)=>Assert.Equal(valid,CashRemittance.IsReference(value));

    [Fact]
    public void Every_filled_place_to_pay_is_offered_and_a_half_filled_one_stops_the_server()
    {
        var set=new Dictionary<string,string>{["Transfer:Name"]="شركة",["Transfer:Beneficiary"]="نقلة",["Transfer:Account"]=" 123 ",
            ["Wallet:Name"]="محفظة",["Wallet:Beneficiary"]="نقلة",["Wallet:Account"]="777",["Office:Address"]="صنعاء",["Office:Hours"]=""};
        CashCollectionChannels Read()=>CashCollectionChannels.Read(k=>set.GetValueOrDefault(k));
        Assert.Equal(["transfer","wallet","office"],Read().Items.Select(i=>i.Method));
        Assert.Equal("123",Read().Items[0].Account);Assert.Null(Read().Items[2].Hours);
        set["Wallet:Account"]="";
        Assert.Contains("Wallet",Assert.Throws<InvalidOperationException>(Read).Message,StringComparison.Ordinal);
        set.Clear();Assert.Empty(Read().Items);
        set["Office:Hours"]="8";Assert.Throws<InvalidOperationException>(Read);
    }
}
