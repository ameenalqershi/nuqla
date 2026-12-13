using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;

namespace Nuqla.IntegrationTests.Geography;

public sealed class FleetDemandTests
{
    private static readonly DateTimeOffset Now = new(2026,12,13,4,0,0,TimeSpan.Zero);
    private static readonly Guid City = Guid.NewGuid();
    private static readonly AuthenticatedActor Control = new(Guid.NewGuid(),Guid.NewGuid(),"control",["map-01.getFleetSnapshot"]);
    private static readonly AuthenticatedActor Captain = new(Guid.NewGuid(),Guid.NewGuid(),"captain",[]);
    // Example thresholds ONLY for tests, not commercial defaults.
    private static readonly FleetDemandReadPolicy Policy = new(TimeSpan.FromSeconds(30),5000,15000,100);
    private static ZoneDemandFacts Zone(int available=4,int pending=4) => new(Guid.NewGuid(),City,"Zone",1,available,pending);
    private static FleetDemandFacts Facts(params ZoneDemandFacts[] zones) =>
        new(1,Now,true,zones.Sum(z=>z.AvailableCaptains),2,3,zones);

    [Theory]
    [InlineData(0,0,"low")]
    [InlineData(0,1,"high")]
    [InlineData(4,0,"low")]
    [InlineData(4,1,"low")]
    [InlineData(4,2,"balanced")]
    [InlineData(4,5,"balanced")]
    [InlineData(4,6,"high")]
    [InlineData(int.MaxValue,int.MaxValue,"balanced")]
    public void Demand_classification_uses_explicit_thresholds_without_overflow(int available,int pending,string expected) =>
        Assert.Equal(expected,Policy.Classify(available,pending));

    [Fact]
    public async Task Fleet_totals_and_zone_counts_preserve_authoritative_values()
    {
        var a=Zone(4,1);
        var b=Zone(2,3);
        var source=new Authority(Facts(a,b));
        var result=await Service(source).GetFleetSnapshotAsync(Control,default);
        Assert.Equal(6,result.Available);
        Assert.Equal(2,result.Busy);
        Assert.Equal(3,result.Offline);
        Assert.Equal(Now,result.ObservedAt);
        Assert.Equal("low",result.Zones.Single(z=>z.ZoneId==a.ZoneId).Demand);
        Assert.Equal("high",result.Zones.Single(z=>z.ZoneId==b.ZoneId).Demand);
        Assert.Equal("getFleetSnapshot",source.Operation);
        Assert.Equal(1,source.Rechecks);
    }

    [Fact]
    public async Task Demand_map_preserves_city_scope_and_known_zero_counts()
    {
        var source=new Authority(Facts(Zone(0,0)));
        var result=await Service(source).GetDemandMapAsync(Captain,City,default);
        Assert.Equal(City,source.CityId);
        Assert.Equal("getDemandMap",source.Operation);
        var item=Assert.Single(result.Zones);
        Assert.Equal(0,item.AvailableCaptains);
        Assert.Equal(0,item.PendingTrips);
        Assert.Equal("low",item.Demand);
    }

    [Fact]
    public async Task Unauthorized_calls_never_query_aggregate_source()
    {
        var source=new Authority(Facts(Zone()));
        var service=Service(source);
        foreach(var actor in new[]{Captain,Control with{Permissions=[]},Control with{SessionId=Guid.Empty}})
            Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>service.GetFleetSnapshotAsync(actor,default))).Status);
        Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>service.GetDemandMapAsync(Control,City,default))).Status);
        Assert.Equal(400,(await Assert.ThrowsAsync<AppFault>(()=>service.GetDemandMapAsync(Captain,Guid.Empty,default))).Status);
        Assert.Equal(0,source.Reads);
    }

    [Theory]
    [InlineData("incomplete")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("negative")]
    [InlineData("total")]
    [InlineData("duplicate")]
    [InlineData("wrong-city")]
    [InlineData("bad-zone")]
    [InlineData("revoked")]
    public async Task Invalid_or_revoked_snapshot_never_becomes_zero_or_leaks_other_city(string fault)
    {
        var zone=Zone();
        var source=new Authority(Facts(zone));
        source.Facts=fault switch
        {
            "incomplete"=>source.Facts with{Complete=false},
            "stale"=>source.Facts with{ObservedAt=Now.AddSeconds(-31)},
            "future"=>source.Facts with{ObservedAt=Now.AddSeconds(1)},
            "negative"=>source.Facts with{Busy=-1},
            "total"=>source.Facts with{Available=5},
            "duplicate"=>Facts(zone,zone),
            "wrong-city"=>Facts(zone with{CityId=Guid.NewGuid()}),
            "bad-zone"=>Facts(zone with{ZoneVersion=0}),
            _=>source.Facts
        };
        source.Current=fault!="revoked";
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Service(source).GetDemandMapAsync(Captain,City,default))).Status);
    }

    [Fact]
    public async Task Denied_source_is_not_a_successful_empty_map()
    {
        var source=new Authority(Facts()) { Denied=true };
        Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(()=>Service(source).GetDemandMapAsync(Captain,City,default))).Status);
    }

    [Fact]
    public void Invalid_policy_is_not_accepted()
    {
        Assert.Throws<ArgumentOutOfRangeException>(()=>new FleetDemandReadPolicy(TimeSpan.Zero,5000,15000,10));
        Assert.Throws<ArgumentException>(()=>new FleetDemandReadPolicy(TimeSpan.FromSeconds(30),15000,5000,10));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new FleetDemandReadPolicy(TimeSpan.FromSeconds(30),5000,15000,0));
    }

    private static FleetDemandService Service(Authority source)=>new(source,Policy,new Clock());
    private sealed class Clock:TimeProvider { public override DateTimeOffset GetUtcNow()=>Now; }
    private sealed class Authority(FleetDemandFacts initial):IFleetDemandAuthority
    {
        public FleetDemandFacts Facts {get;set;}=initial;
        public bool Current {get;set;}=true;
        public bool Denied {get;set;}
        public int Reads {get;private set;}
        public int Rechecks {get;private set;}
        public string? Operation {get;private set;}
        public Guid? CityId {get;private set;}
        public Task<FleetDemandFacts?> ReadAsync(AuthenticatedActor actor,string operation,Guid? cityId,CancellationToken ct)
        { Reads++; Operation=operation; CityId=cityId; return Task.FromResult<FleetDemandFacts?>(Denied?null:Facts); }
        public Task<bool> IsCurrentAsync(AuthenticatedActor actor,string operation,Guid? cityId,long revision,CancellationToken ct)
        { Rechecks++; Assert.Equal(Operation,operation); Assert.Equal(CityId,cityId); Assert.Equal(Facts.Revision,revision); return Task.FromResult(Current); }
    }
}
