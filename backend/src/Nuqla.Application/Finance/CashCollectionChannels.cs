using Nuqla.Contracts.V1;

namespace Nuqla.Application.Finance;

/// <summary>Where captains pay the commission. The operator sets these on the server only:
/// nobody can redirect payments from inside an application.</summary>
public sealed record CashCollectionChannels(IReadOnlyList<CollectionChannel> Items)
{
    public static readonly CashCollectionChannels None=new([]);

    /// <summary>An empty channel is not offered. A half filled one stops the server, because
    /// a captain could otherwise pay to the wrong place.</summary>
    public static CashCollectionChannels Read(Func<string,string?> setting)
    {
        string? Value(string key)=>setting(key)?.Trim() is {Length:>0} value?
            value.Length<=120&&!value.Any(char.IsControl)?value:throw Bad(key):null;
        var items=new List<CollectionChannel>();
        foreach(var (section,method) in new[]{("Transfer","transfer"),("Wallet","wallet")})
        {
            var (name,beneficiary,account)=(Value(section+":Name"),Value(section+":Beneficiary"),Value(section+":Account"));
            if(name is null&&beneficiary is null&&account is null)continue;
            if(name is null||beneficiary is null||account is null)throw Bad(section);
            items.Add(new(method,name,Beneficiary:beneficiary,Account:account));
        }
        var (address,hours)=(Value("Office:Address"),Value("Office:Hours"));
        if(address is not null)items.Add(new("office",Value("Office:Name")??"مكتب نقلة",Address:address,Hours:hours));
        else if(hours is not null||Value("Office:Name") is not null)throw Bad("Office");
        return new(items);
    }
    private static InvalidOperationException Bad(string key)=>new($"CashFinance:Collection:{key} is incomplete or invalid.");
}
