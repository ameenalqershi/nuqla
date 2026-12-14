using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;

namespace Nuqla.IntegrationTests.Geography;

public sealed class FleetReportingAggregateTests
{
    private static readonly DateTimeOffset Now=new(2026,12,13,4,0,0,TimeSpan.Zero);
    private static readonly Guid City=Guid.NewGuid();
    private static readonly AuthenticatedActor Staff=new(Guid.NewGuid(),Guid.NewGuid(),"control",
        ["adm-01.getDashboard","adm-01.getDemandForecast"]);
    private static ZoneDemandFacts Zone(int available=2,int pending=3)=>new(Guid.NewGuid(),City,"Zone",1,available,pending);
    private static FleetReportingAggregate Facts(params ZoneDemandFacts[] zones)=>
        new(City,1,Now,true,zones.Sum(z=>z.AvailableCaptains),zones.Sum(z=>z.PendingTrips),zones);

    [Theory]
    [InlineData("getDashboard")]
    [InlineData("getDemandForecast")]
    public async Task Exact_report_permission_and_selection_preserve_aggregate_only_facts(string op)
    {
        var a=Zone();var b=Zone(0,0);
        var source=new Source(Facts(a,b));
        var service=Service(source);
        var selection=new FleetReportingSelection(op,City,[b.ZoneId,a.ZoneId]);
        var result=await service.ReadAsync(Staff,selection,default);
        Assert.Equal(2,result.AvailableCaptains);
        Assert.Equal(3,result.PendingTrips);
        Assert.Equal(new[]{a.ZoneId,b.ZoneId}.OrderBy(x=>x),result.Zones.Select(z=>z.ZoneId));
        Assert.Equal(1,source.Rechecks);
        await service.RequireCurrentAsync(Staff,selection,result,default);
        Assert.Equal(2,source.Rechecks);
        source.Current=false;
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>service.RequireCurrentAsync(Staff,selection,result,default))).Status);
    }

    [Fact]
    public async Task Map_permission_or_wrong_report_permission_never_grants_reporting_scope()
    {
        var source=new Source(Facts(Zone()));
        var service=Service(source);
        foreach(var actor in new[]{Staff with{Permissions=["map-01.getFleetSnapshot"]},
            Staff with{Permissions=["adm-01.getDemandForecast"]},Staff with{SessionId=Guid.Empty},Staff with{Role="captain"}})
            Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>service.ReadAsync(actor,new("getDashboard",City,null),default))).Status);
        Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>service.ReadAsync(Staff,new("getFleetSnapshot",City,null),default))).Status);
        Assert.Equal(0,source.Reads);
    }

    [Theory]
    [InlineData("wrong-city")]
    [InlineData("missing-zone")]
    [InlineData("extra-zone")]
    [InlineData("duplicate")]
    [InlineData("pending-total")]
    [InlineData("available-total")]
    [InlineData("incomplete")]
    [InlineData("future")]
    [InlineData("old")]
    [InlineData("revoked")]
    [InlineData("no-revision")]
    public async Task Invalid_scope_or_incomplete_projection_never_returns_zero_or_unscoped_facts(string error)
    {
        var a=Zone();var b=Zone();
        var source=new Source(Facts(a,b));
        source.Facts=error switch
        {
            "wrong-city"=>Facts(a,b with{CityId=Guid.NewGuid()}),
            "missing-zone"=>Facts(a),
            "extra-zone"=>Facts(a,b,Zone()),
            "duplicate"=>Facts(a,a),
            "pending-total"=>source.Facts with{PendingTrips=0},
            "available-total"=>source.Facts with{AvailableCaptains=0},
            "incomplete"=>source.Facts with{Complete=false},
            "future"=>source.Facts with{ObservedAt=Now.AddSeconds(1)},
            "old"=>source.Facts with{ObservedAt=Now.AddSeconds(-31)},
            "no-revision"=>source.Facts with{Revision=0},
            _=>source.Facts
        };
        source.Current=error!="revoked";
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>Service(source)
            .ReadAsync(Staff,new("getDashboard",City,[a.ZoneId,b.ZoneId]),default))).Status);
    }

    [Fact]
    public async Task Known_empty_city_is_not_equivalent_to_unavailable_source()
    {
        var source=new Source(Facts());
        Assert.Empty((await Service(source).ReadAsync(Staff,new("getDashboard",City,null),default)).Zones);
        source.Denied=true;
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>Service(source)
            .ReadAsync(Staff,new("getDashboard",City,null),default))).Status);
    }

    [Fact]
    public async Task Composite_report_cannot_reuse_expired_snapshot()
    {
        var source=new Source(Facts(Zone()));
        var clock=new Clock();
        var service=new FleetReportingAggregateService(source,clock,TimeSpan.FromSeconds(30),100);
        var selection=new FleetReportingSelection("getDashboard",City,null);
        var result=await service.ReadAsync(Staff,selection,default);
        clock.Current=Now.AddSeconds(31);
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>service.RequireCurrentAsync(Staff,selection,result,default))).Status);
    }

    [Theory]
    [InlineData("actor")]
    [InlineData("session")]
    [InlineData("operation")]
    [InlineData("zone-scope")]
    [InlineData("tampered-count")]
    [InlineData("tampered-revision")]
    [InlineData("unstamped")]
    public async Task Revision_reuse_cannot_substitute_another_read_or_mutate_facts(string fault)
    {
        var zone=Zone();
        var source=new Source(Facts(zone));
        var service=Service(source);
        var request=new FleetReportingSelection("getDashboard",City,null);
        var actor=Staff;
        var result=await service.ReadAsync(actor,request,default);
        switch(fault)
        {
            case "actor":actor=actor with{Id=Guid.NewGuid()};break;
            case "session":actor=actor with{SessionId=Guid.NewGuid()};break;
            case "operation":request=request with{Operation="getDemandForecast"};break;
            case "zone-scope":request=request with{ZoneIds=[zone.ZoneId]};break;
            case "tampered-count":result=result with{AvailableCaptains=3,Zones=[zone with{AvailableCaptains=3}]};break;
            case "tampered-revision":result=result with{Revision=2};break;
            case "unstamped":result=Facts(zone);break;
        }
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>service.RequireCurrentAsync(actor,request,result,default))).Status);
        Assert.Equal(1,source.Rechecks);
    }

    [Fact]
    public async Task Source_collection_mutation_does_not_alter_returned_evidence()
    {
        var zone=Zone();
        var rows=new[]{zone};
        var source=new Source(Facts(rows));
        var service=Service(source);
        var selection=new FleetReportingSelection("getDashboard",City,null);
        var result=await service.ReadAsync(Staff,selection,default);
        rows[0]=zone with{AvailableCaptains=100};
        Assert.Equal(zone,Assert.Single(result.Zones));
        await service.RequireCurrentAsync(Staff,selection,result,default);
    }

    private static FleetReportingAggregateService Service(Source source)=>new(source,new Clock(),TimeSpan.FromSeconds(30),100);
    private sealed class Clock:TimeProvider
    {public DateTimeOffset Current{get;set;}=Now;public override DateTimeOffset GetUtcNow()=>Current;}
    private sealed class Source(FleetReportingAggregate initial):IFleetReportingAggregateAuthority
    {
        public FleetReportingAggregate Facts{get;set;}=initial;
        public bool Current{get;set;}=true;
        public bool Denied{get;set;}
        public int Reads{get;private set;}
        public int Rechecks{get;private set;}
        private FleetReportingSelection? request;
        public Task<FleetReportingAggregate?> ReadAsync(AuthenticatedActor actor,FleetReportingSelection selection,CancellationToken ct)
        {Reads++;request=selection;return Task.FromResult<FleetReportingAggregate?>(Denied?null:Facts);}
        public Task<bool> IsCurrentAsync(AuthenticatedActor actor,FleetReportingSelection selection,long revision,CancellationToken ct)
        {
            Rechecks++;
            Assert.Equal(request!.Operation,selection.Operation);
            Assert.Equal(request.CityId,selection.CityId);
            Assert.Equal(request.ZoneIds,selection.ZoneIds);
            Assert.Equal(Facts.Revision,revision);
            return Task.FromResult(Current);
        }
    }
}
