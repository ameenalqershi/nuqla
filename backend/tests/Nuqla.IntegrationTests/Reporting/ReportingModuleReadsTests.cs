using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Application.Support;
using Nuqla.Domain.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class ReportingModuleReadsTests
{
    private static readonly DateTimeOffset Now = new(2026,12,13,6,0,0,TimeSpan.Zero);
    private static readonly Guid City = Guid.NewGuid();
    private static readonly Guid Zone = Guid.NewGuid();
    private static readonly AuthenticatedActor Actor = new(Guid.NewGuid(),Guid.NewGuid(),"control",
        ["adm-01.getDashboard","adm-01.getDemandForecast","adm-01.getRiderReport"]);

    [Fact]
    public async Task Fleet_bridge_retains_original_selection_and_revalidates_exact_revision()
    {
        var authority = new FleetAuthority();
        var reader = new ReportingFleetReader(new FleetReportingAggregateService(authority,new Clock(),TimeSpan.FromMinutes(5),100));
        var ids = new[] {Zone};
        var read = await reader.ReadAsync(Actor,new("getDemandForecast",City,ids),default);
        ids[0] = Guid.NewGuid();
        Assert.Equal(Zone,Assert.Single(read.Selection.ZoneIds!));
        Assert.Equal(2,read.Facts.AvailableCaptains);
        var fence = new ReportCompositeFence("getDemandForecast",Actor.Id,Actor.SessionId,City,[Zone],[read.Revision,new("history",1)]);
        await reader.RequireCurrentAsync(Actor,read,fence,default);
        Assert.Equal(2,authority.Checks);
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>reader.RequireCurrentAsync(Actor,read,fence with { ZoneIds=null },default))).Status);
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>reader.RequireCurrentAsync(Actor,read,fence with { Sources=[new("fleet",2),new("history",1)] },default))).Status);
        authority.Current=false;
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>reader.RequireCurrentAsync(Actor,read,fence,default))).Status);
    }

    [Fact]
    public async Task Complaint_bridge_preserves_every_filter_and_exact_original_support_evidence()
    {
        var scope = new Scope();
        var support = new SupportReader();
        var reader = new ReportingComplaintReader(support,scope,new Clock());
        var selection = new ReportSelection("riders",Now.AddDays(-1),Now,Zone,City,Guid.NewGuid(),Guid.NewGuid(),"completed");
        var read = await reader.ReadAsync(Actor,selection,default);
        Assert.Equal(new SupportReportRequest("getRiderReport",City,selection.From,selection.To,Zone,selection.CategoryId,selection.PaymentMethodId,selection.Status),support.Request);
        Assert.Equal(3,read.Count);
        var fence = new OperationalReportFence("getRiderReport",Actor.Id,Actor.SessionId,selection,[new("identity","id"),new("trips","trip"),read.Evidence]);
        await reader.RequireCurrentAsync(Actor,read,fence,default);
        Assert.Same(support.Original,support.Checked);
        support.Current=false;
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>reader.RequireCurrentAsync(Actor,read,fence,default))).Status);
        scope.Allowed=false;
        Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>reader.RequireCurrentAsync(Actor,read,fence,default))).Status);
        scope.Allowed=true;
        support.Metric="openSupportTickets";
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>reader.ReadAsync(Actor,selection,default))).Status);
        Assert.Equal(503,(await Assert.ThrowsAsync<AppFault>(()=>reader.ReadAsync(Actor,new("riders",selection.From,selection.To),default))).Status);
    }

    private sealed class Clock:TimeProvider { public override DateTimeOffset GetUtcNow()=>Now; }
    private sealed class FleetAuthority:IFleetReportingAggregateAuthority
    {
        public bool Current=true;
        public int Checks;
        public Task<FleetReportingAggregate?> ReadAsync(AuthenticatedActor actor,FleetReportingSelection selection,CancellationToken ct)=>
            Task.FromResult<FleetReportingAggregate?>(new(City,1,Now,true,2,3,[new(Zone,City,"Zone",1,2,3)]));
        public Task<bool> IsCurrentAsync(AuthenticatedActor actor,FleetReportingSelection selection,long revision,CancellationToken ct)
        { Checks++; return Task.FromResult(Current && revision==1 && selection.CityId==City && selection.ZoneIds?.SequenceEqual([Zone])==true); }
    }
    private sealed class Scope:IReportScope
    {
        public bool Allowed=true;
        public Task<bool> AllowsAsync(AuthenticatedActor actor,string operation,ReportSelection selection,CancellationToken ct)=>Task.FromResult(Allowed);
    }
    private sealed class SupportReader:ISupportReportingReader
    {
        public bool Current=true;
        public string Metric="riderComplaintTickets";
        public SupportReportRequest? Request;
        public SupportReportFacts? Original;
        public SupportReportFacts? Checked;
        public Task<SupportReportFacts?> ReadAsync(AuthenticatedActor actor,SupportReportRequest request,CancellationToken ct)
        { Request=request; Original=new(Metric,3,Now,"scope-v1",new string('A',64)); return Task.FromResult<SupportReportFacts?>(Original); }
        public Task<bool> IsCurrentAsync(AuthenticatedActor actor,SupportReportRequest request,SupportReportFacts facts,CancellationToken ct)
        { Checked=facts; return Task.FromResult(Current && ReferenceEquals(Original,facts) && request==Request); }
    }
}
