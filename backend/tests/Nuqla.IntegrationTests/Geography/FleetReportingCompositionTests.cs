using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.IntegrationTests.Geography;

// Cross-module application qualification. Actual MAP validation/read stamp
// and ADM composite fence/report calculation. External source ports remain
// controlled, not a production source, history or authorization adapter.
public sealed class FleetReportingCompositionTests
{
    private static readonly DateTimeOffset Now=new(2026,12,13,4,0,0,TimeSpan.Zero);
    private static readonly Guid City=Guid.NewGuid(), Zone=Guid.NewGuid();
    private static readonly AuthenticatedActor Staff=new(Guid.NewGuid(),Guid.NewGuid(),"control",
        ["adm-01.getDashboard","adm-01.getDemandForecast"]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Actual_map_and_adm_services_preserve_scoped_counts_and_recheck_original_evidence(bool forecast)
    {
        var f=new Fixture();
        if(forecast)
        {
            var report=await f.Service.ForecastAsync(Staff,City,default);
            var zone=Assert.Single(report.Zones);
            Assert.Equal(Zone,zone.ZoneId);
            Assert.Equal(3,zone.AvailableCaptains);
            Assert.Equal(4,zone.PendingTrips);
            Assert.Equal(3,report.RecommendedCaptainCount);
        }
        else
        {
            var report=await f.Service.DashboardAsync(Staff,default);
            Assert.Equal(City,report.CityId);
            Assert.Equal(3,report.AvailableCaptains);
            Assert.Equal(4,report.PendingTrips);
        }
        Assert.Equal(1,f.Authority.Reads);
        Assert.Equal(2,f.Authority.Rechecks);
    }

    [Theory]
    [InlineData(false,"revoked")]
    [InlineData(true,"revoked")]
    [InlineData(false,"expired")]
    [InlineData(true,"expired")]
    [InlineData(false,"substitute")]
    [InlineData(true,"substitute")]
    [InlineData(false,"changed-revision")]
    [InlineData(true,"changed-revision")]
    public async Task Composite_report_fails_closed_when_original_fleet_evidence_is_no_longer_valid(bool forecast,string fault)
    {
        var f=new Fixture();
        f.Source.Fault=fault;
        var error=await Assert.ThrowsAsync<AppFault>(async () =>
        {
            if(forecast) await f.Service.ForecastAsync(Staff,City,default);
            else await f.Service.DashboardAsync(Staff,default);
        });
        Assert.Equal(503,error.Status);
        Assert.Equal("report_source_unavailable",error.Code);
    }

    private sealed class Fixture
    {
        public Clock Time{get;}=new();
        public Authority Authority{get;}=new();
        public Source Source{get;}
        public DashboardReportService Service{get;}
        public Fixture()
        {
            var map=new FleetReportingAggregateService(Authority,Time,TimeSpan.FromSeconds(30),100);
            Source=new Source(map,Authority,Time);
            Service=new(Source,new UnusedScope(),Time,new ForecastPolicy(2,2,5000,15000,TimeSpan.FromMinutes(2)));
        }
    }

    private sealed class Clock:TimeProvider
    {
        public DateTimeOffset Current{get;set;}=Now;
        public override DateTimeOffset GetUtcNow()=>Current;
    }

    private sealed class Authority:IFleetReportingAggregateAuthority
    {
        public bool Allowed{get;set;}=true;
        public long Revision{get;set;}=7;
        public int Reads{get;private set;}
        public int Rechecks{get;private set;}
        public Task<FleetReportingAggregate?> ReadAsync(AuthenticatedActor actor,FleetReportingSelection selection,CancellationToken ct)
        {
            Reads++;
            Assert.Equal(Staff.Id,actor.Id);
            Assert.Equal(Staff.SessionId,actor.SessionId);
            Assert.Equal(City,selection.CityId);
            Assert.Equal(Zone,Assert.Single(selection.ZoneIds!));
            return Task.FromResult<FleetReportingAggregate?>(new(City,Revision,Now,true,3,4,
                [new(Zone,City,"Test zone",1,3,4)]));
        }
        public Task<bool> IsCurrentAsync(AuthenticatedActor actor,FleetReportingSelection selection,long revision,CancellationToken ct)
        {
            Rechecks++;
            return Task.FromResult(Allowed&&revision==Revision);
        }
    }

    private sealed class Source(FleetReportingAggregateService map,Authority authority,Clock clock):IDashboardReportSource
    {
        private FleetReportingAggregate? original;
        private FleetReportingSelection? selection;
        public string? Fault{get;set;}
        private async Task<ReportCompositeFence> Read(AuthenticatedActor actor,string op,CancellationToken ct)
        {
            selection=new(op,City,[Zone]);
            original=await map.ReadAsync(actor,selection,ct);
            var names=op=="getDashboard"?new[]{"alerts","captainReviews","finance","fleet","trips"}:new[]{"fleet","history"};
            return new(op,actor.Id,actor.SessionId,City,[Zone],names.Select(n=>new ReportSourceRevision(n,n=="fleet"?original.Revision:1)).ToArray());
        }
        public async Task<DashboardFacts?> DashboardAsync(AuthenticatedActor actor,CancellationToken ct)
        {
            var fence=await Read(actor,"getDashboard",ct);
            return new(City,"Test city",Now,4,2,new Money(1000,"YER"),new Money(500,"YER"),
                original!.AvailableCaptains,original.PendingTrips,0,0,[],fence);
        }
        public async Task<ForecastFacts?> ForecastAsync(AuthenticatedActor actor,Guid? cityId,CancellationToken ct)
        {
            var fence=await Read(actor,"getDemandForecast",ct);
            return new(City,Now,original!.Zones.Select(z=>new ForecastZoneFacts(z.ZoneId,z.ZoneName,
                z.AvailableCaptains,z.PendingTrips,Now.AddHours(1),[4,6])).ToArray(),[],
                Now.AddMinutes(30),Now.AddHours(2),fence);
        }
        public Task<bool> IsCurrentAsync(AuthenticatedActor actor,string operation,Guid? cityId,CancellationToken ct)=>
            Task.FromResult(actor.Id==Staff.Id&&actor.SessionId==Staff.SessionId&&(cityId is null||cityId==City));
        public async Task<bool> IsSnapshotCurrentAsync(AuthenticatedActor actor,ReportCompositeFence fence,CancellationToken ct)
        {
            Assert.Equal(original!.Revision,fence.Sources.Single(s=>s.Source=="fleet").Revision);
            Assert.Equal(selection!.Operation,fence.Operation);
            Assert.Equal(Zone,Assert.Single(fence.ZoneIds!));
            switch(Fault)
            {
                case "revoked":authority.Allowed=false;break;
                case "expired":clock.Current=Now.AddSeconds(31);break;
                case "changed-revision":authority.Revision++;break;
                case "substitute":
                    // Identical revision and aggregate values are insufficient if
                    // the original service-issued stamp is not retained.
                    original=new(original.CityId,original.Revision,original.ObservedAt,original.Complete,
                        original.AvailableCaptains,original.PendingTrips,original.Zones);
                    break;
            }
            await map.RequireCurrentAsync(actor,selection,original,ct);
            return true;
        }
        public Task<AnalyticsFacts?> AnalyticsAsync(AuthenticatedActor actor,Guid? cityId,DateTimeOffset? from,DateTimeOffset? to,CancellationToken ct)=>throw new NotSupportedException();
        public Task<ReportSummary?> SummaryAsync(AuthenticatedActor actor,ReportSelection selection,CancellationToken ct)=>throw new NotSupportedException();
        public Task<IReadOnlyList<LiveEvent>?> EventsAsync(AuthenticatedActor actor,long after,int take,CancellationToken ct)=>throw new NotSupportedException();
    }

    private sealed class UnusedScope:IReportScope
    {
        public Task<bool> AllowsAsync(AuthenticatedActor actor,string operation,ReportSelection selection,CancellationToken ct)=>
            throw new NotSupportedException();
    }
}
