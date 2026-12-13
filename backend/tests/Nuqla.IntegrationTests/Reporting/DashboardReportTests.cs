using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class DashboardReportTests
{
    private static readonly DateTimeOffset Now = new(2026,12,13,5,0,0,TimeSpan.Zero);
    private static readonly Guid City = Guid.NewGuid();
    private static readonly AuthenticatedActor Actor = new(Guid.NewGuid(), Guid.NewGuid(), "control",
        ["adm-01.getDashboard","adm-01.getAnalyticsSummary","adm-01.getDemandForecast","adm-01.listEvents","adm-01.getReportSummary"]);
    private static readonly ForecastPolicy Policy = new(3,2,5000,10000,TimeSpan.FromMinutes(5));

    [Fact]
    public async Task Dashboard_and_analytics_compute_actual_changes_and_reject_missing_baselines()
    {
        var p = new Ports();
        var s = new DashboardReportService(p,p,new Clock(),Policy);
        var d = await s.DashboardAsync(Actor,default);
        Assert.Equal(2500,d.TripChangeBasisPoints);
        Assert.Equal(-2000,d.RevenueChangeBasisPoints);
        var a = await s.AnalyticsAsync(Actor,City,Now.AddDays(-1),Now,default);
        Assert.Equal(8000,a.CompletionBasisPoints);
        Assert.Equal(1000,a.CompletionChangeBasisPoints);
        Assert.Equal(-10,a.WaitChangeSeconds);
        p.ZeroBaseline = true;
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(() => s.DashboardAsync(Actor,default))).Status);
        Assert.Equal(400,(await Assert.ThrowsAsync<AppFault>(() => s.AnalyticsAsync(Actor,City,Now,null,default))).Status);
    }

    [Fact]
    public async Task Forecast_requires_explicit_policy_fresh_complete_samples_and_scope()
    {
        var p = new Ports();
        var s = new DashboardReportService(p,p,new Clock(),Policy);
        var f = await s.ForecastAsync(Actor,City,default);
        Assert.Equal(4,f.RecommendedCaptainCount);
        Assert.Equal("high",Assert.Single(f.ForecastZones).Demand);
        Assert.Equal("balanced",Assert.Single(f.Zones).Demand);
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(() =>
            new DashboardReportService(p,p,new Clock()).ForecastAsync(Actor,City,default))).Status);
        p.Stale = true;
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(() => s.ForecastAsync(Actor,City,default))).Status);
        p.Stale = false; p.Incomplete = true;
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(() => s.ForecastAsync(Actor,City,default))).Status);
        p.Incomplete = false; p.Revoke = true;
        Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(() => s.ForecastAsync(Actor,City,default))).Status);
    }

    [Fact]
    public async Task Events_page_is_stable_and_bound_to_session_with_scope_recheck()
    {
        var p = new Ports();
        var s = new DashboardReportService(p,p,new Clock(),Policy);
        var page = await s.EventsAsync(Actor,null,1,default);
        Assert.Equal(1,Assert.Single(page.Items).Sequence);
        Assert.NotNull(page.NextCursor);
        Assert.Equal(400,(await Assert.ThrowsAsync<AppFault>(() =>
            s.EventsAsync(Actor with {SessionId=Guid.NewGuid()},page.NextCursor,1,default))).Status);
        var second = await s.EventsAsync(Actor,page.NextCursor,1,default);
        Assert.Equal(2,Assert.Single(second.Items).Sequence);
        Assert.Null(second.NextCursor);
        p.Revoke = true;
        Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(() => s.EventsAsync(Actor,null,1,default))).Status);
    }

    [Fact]
    public async Task Summary_checks_exact_filters_and_rejects_wrong_projection_or_nonfinite_metrics()
    {
        var p = new Ports();
        var s = new DashboardReportService(p,p,new Clock(),Policy);
        var request = new ReportRequest("trips",Now.AddDays(-1),Now,CityId:City);
        var result = await s.SummaryAsync(Actor,request,default);
        Assert.Equal("trips",result.Kind);
        Assert.Equal(City,p.LastSelection!.CityId);
        p.Incomplete = true;
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(() => s.SummaryAsync(Actor,request,default))).Status);
        Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(() =>
            s.SummaryAsync(Actor with {Permissions=[]},request,default))).Status);
    }

    private sealed class Clock : TimeProvider {public override DateTimeOffset GetUtcNow()=>Now;}
    private sealed class Ports : IDashboardReportSource,IReportScope
    {
        public bool Stale {get;set;}
        public bool Incomplete {get;set;}
        public bool ZeroBaseline {get;set;}
        public bool Revoke {get;set;}
        private bool read;
        public ReportSelection? LastSelection {get;private set;}
        private readonly LiveEvent[] events = [
            new(Guid.NewGuid(),1,Now,"trip.changed",Guid.NewGuid(),1),
            new(Guid.NewGuid(),2,Now,"trip.changed",Guid.NewGuid(),2)];
        public Task<bool> AllowsAsync(AuthenticatedActor actor,string operation,ReportSelection selection,CancellationToken ct)=>Task.FromResult(true);
        public Task<bool> IsCurrentAsync(AuthenticatedActor actor,string operation,Guid? cityId,CancellationToken ct)
        {
            // Revocation simulates permission loss after the read. Reset for initial check.
            if (Revoke && read) {read=false;return Task.FromResult(false);}
            return Task.FromResult(true);
        }
        public Task<DashboardFacts?> DashboardAsync(AuthenticatedActor actor,CancellationToken ct)=>
            Task.FromResult<DashboardFacts?>(new(City,"City",Now,10,ZeroBaseline?0:8,new(80,"YER"),new(100,"YER"),2,3,1,1,[]));
        public Task<AnalyticsFacts?> AnalyticsAsync(AuthenticatedActor actor,Guid? cityId,DateTimeOffset? from,DateTimeOffset? to,CancellationToken ct)=>
            Task.FromResult<AnalyticsFacts?>(new(City,10,8,1,10,7,2,30,40,4.5,[],null,null));
        public Task<ReportSummary?> SummaryAsync(AuthenticatedActor actor,ReportSelection selection,CancellationToken ct)
        {
            LastSelection=selection;
            return Task.FromResult<ReportSummary?>(new(selection.Kind,[new("count",Incomplete?double.NaN:3,"count")],[],selection.From,selection.To));
        }
        public Task<ForecastFacts?> ForecastAsync(AuthenticatedActor actor,Guid? cityId,CancellationToken ct)
        {
            read=Revoke;
            return Task.FromResult<ForecastFacts?>(new(City,Stale?Now.AddMinutes(-6):Now,
                [new(Guid.NewGuid(),"Zone",3,4,Now.AddHours(1),Incomplete?[6,8]:[6,8,8])],[],Now.AddHours(1),Now.AddHours(2)));
        }
        public Task<IReadOnlyList<LiveEvent>?> EventsAsync(AuthenticatedActor actor,long after,int take,CancellationToken ct)
        {
            read=Revoke;
            return Task.FromResult<IReadOnlyList<LiveEvent>?>(events.Where(x=>x.Sequence>after).Take(take).ToArray());
        }
    }
}
