using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Domain.Geography;

namespace Nuqla.IntegrationTests.Geography;

public sealed class CaptainLocationTests
{
    private static readonly DateTimeOffset Now = new(2026,12,13,4,0,0,TimeSpan.Zero);
    private static readonly AuthenticatedActor Staff = new(Guid.NewGuid(), Guid.NewGuid(), "control", ["map-01.listCaptainLocations"]);
    private static CaptainLocationScope Scope(int id, string state = "online") =>
        new(new Guid(id,0,0,new byte[8]), 2, 3, Now.AddMinutes(-1), state);
    private static LocationObservation Observation(int seconds = -5, double accuracy = 10) =>
        new(new(15.35,44.2), Now.AddSeconds(seconds), accuracy, 1);

    [Fact]
    public async Task Lists_only_fresh_scoped_observations_with_actual_duty()
    {
        var f = new Fixture();
        f.Authority.Scopes = [Scope(1), Scope(2,"busy"), Scope(3,"break"), Scope(4)];
        f.Tracking.Rows[Scope(1).CaptainId] = Observation();
        f.Tracking.Rows[Scope(2).CaptainId] = Observation(-6);
        f.Tracking.Rows[Scope(3).CaptainId] = Observation(-7);
        f.Tracking.Rows[Scope(4).CaptainId] = Observation(-61);
        f.Tracking.Rows[Scope(5).CaptainId] = Observation();
        var result = await f.Service.ListAsync(Staff,null,10,default);
        Assert.Equal(new[]{"online","busy","break"},result.Items.Select(x=>x.Availability));
        Assert.Equal(6,f.Authority.Rechecked.Count);
        Assert.DoesNotContain(Scope(5).CaptainId,f.Tracking.Reads);
        Assert.Null(result.NextCursor);
    }

    [Fact]
    public async Task Empty_page_advances_by_authorized_scanned_ids()
    {
        var f = new Fixture();
        f.Authority.Scopes = [Scope(1),Scope(2),Scope(3)];
        f.Tracking.Rows[Scope(3).CaptainId] = Observation();
        var first = await f.Service.ListAsync(Staff,null,2,default);
        Assert.Empty(first.Items);
        Assert.Equal(Scope(2).CaptainId.ToString("N"),first.NextCursor);
        var second = await f.Service.ListAsync(Staff,first.NextCursor,2,default);
        Assert.Equal(Scope(3).CaptainId,Assert.Single(second.Items).CaptainId);
        Assert.Null(second.NextCursor);
    }

    [Fact]
    public async Task Missing_permission_or_invalid_cursor_never_reads_coordinates()
    {
        var f = new Fixture();
        foreach(var actor in new[]{Staff with {Role="rider"}, Staff with {Permissions=[]}, Staff with {SessionId=Guid.Empty}})
            Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>f.Service.ListAsync(actor,null,10,default))).Status);
        Assert.Equal(400,(await Assert.ThrowsAsync<AppFault>(()=>f.Service.ListAsync(Staff,"bad",10,default))).Status);
        Assert.Equal(400,(await Assert.ThrowsAsync<AppFault>(()=>f.Service.ListAsync(Staff,null,101,default))).Status);
        Assert.Equal(0,f.Authority.ListCalls);
        Assert.Empty(f.Tracking.Reads);
    }

    [Theory]
    [InlineData(-61,10)]
    [InlineData(1,10)]
    [InlineData(-5,51)]
    public async Task Stale_future_or_inaccurate_coordinates_are_not_disclosed(int seconds,double accuracy)
    {
        var f = new Fixture();
        f.Authority.Scopes = [Scope(1)];
        f.Tracking.Rows[Scope(1).CaptainId] = Observation(seconds,accuracy);
        Assert.Empty((await f.Service.ListAsync(Staff,null,10,default)).Items);
        Assert.Empty(f.Authority.Rechecked);
    }

    [Theory]
    [InlineData("offline")]
    [InlineData("unknown")]
    public async Task Untrackable_duty_fails_closed_before_gps_lookup(string state)
    {
        var f = new Fixture();
        f.Authority.Scopes = [Scope(1,state)];
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>f.Service.ListAsync(Staff,null,10,default))).Status);
        Assert.Empty(f.Tracking.Reads);
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("duty")]
    [InlineData("scope")]
    public async Task Changed_or_revoked_authority_fails_entire_page(string change)
    {
        var f = new Fixture();
        var row = Scope(1);
        f.Authority.Scopes = [row];
        f.Tracking.Rows[row.CaptainId] = Observation();
        f.Authority.Resolve = _=>change switch
        {
            "revoked"=>null,
            "duty"=>row with {DutyVersion=3},
            _=>row with {ScopeVersion=4}
        };
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>f.Service.ListAsync(Staff,null,10,default))).Status);
        Assert.Single(f.Authority.Rechecked);
    }

    [Fact]
    public async Task Location_before_tracking_authorization_is_not_disclosed()
    {
        var f = new Fixture();
        var row = Scope(1) with {TrackingSince=Now.AddSeconds(-2)};
        f.Authority.Scopes = [row];
        f.Tracking.Rows[row.CaptainId] = Observation(-5);
        Assert.Empty((await f.Service.ListAsync(Staff,null,10,default)).Items);
    }

    [Fact]
    public async Task Duplicate_authority_rows_fail_before_any_location_read()
    {
        var f = new Fixture();
        f.Authority.Scopes = [Scope(1),Scope(1)];
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>f.Service.ListAsync(Staff,null,10,default))).Status);
        Assert.Empty(f.Tracking.Reads);
    }

    [Fact]
    public async Task Earlier_row_expiring_during_later_scope_check_is_excluded()
    {
        var f=new Fixture();
        var a=Scope(1);var b=Scope(2);
        f.Authority.Scopes=[a,b];
        f.Tracking.Rows[a.CaptainId]=Observation(-59);
        f.Tracking.Rows[b.CaptainId]=Observation(-5);
        f.Authority.Resolve=id=>
        {
            if(id==b.CaptainId) f.Time.Current=Now.AddSeconds(2);
            return id==a.CaptainId?a:b;
        };
        var page=await f.Service.ListAsync(Staff,null,10,default);
        Assert.Equal(b.CaptainId,Assert.Single(page.Items).CaptainId);
    }

    [Fact]
    public async Task Earlier_row_revoked_during_later_scope_check_rejects_page()
    {
        var f=new Fixture();
        var a=Scope(1);var b=Scope(2);
        f.Authority.Scopes=[a,b];
        f.Tracking.Rows[a.CaptainId]=Observation();
        f.Tracking.Rows[b.CaptainId]=Observation();
        var revoked=false;
        f.Authority.Resolve=id=>
        {
            if(id==b.CaptainId){revoked=true;return b;}
            return revoked?null:a;
        };
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>f.Service.ListAsync(Staff,null,10,default))).Status);
    }

    private sealed class Fixture
    {
        public AuthorityPort Authority { get; } = new();
        public TrackingPort Tracking { get; } = new();
        public Clock Time {get;}=new();
        public CaptainLocationService Service => new(Authority,Tracking,
            new LocationAcceptancePolicy(TimeSpan.FromMinutes(1),TimeSpan.Zero,50),Time);
    }
    private sealed class Clock : TimeProvider { public DateTimeOffset Current{get;set;}=Now; public override DateTimeOffset GetUtcNow()=>Current; }
    private sealed class AuthorityPort : ICaptainLocationAuthority
    {
        public CaptainLocationScope[] Scopes {get;set;}=[];
        public List<Guid> Rechecked {get;}=[];
        public int ListCalls {get;private set;}
        public Func<Guid,CaptainLocationScope?>? Resolve {get;set;}
        public Task<IReadOnlyList<CaptainLocationScope>> ListAsync(AuthenticatedActor actor,Guid? after,int take,CancellationToken ct)
        {
            ListCalls++;
            return Task.FromResult<IReadOnlyList<CaptainLocationScope>>(Scopes.Where(s=>after==null||s.CaptainId.CompareTo(after.Value)>0).Take(take).ToArray());
        }
        public Task<CaptainLocationScope?> ResolveAsync(AuthenticatedActor actor,Guid captainId,GeoCoordinate observedPoint,CancellationToken ct)
        {
            Rechecked.Add(captainId);
            Assert.Equal(new GeoCoordinate(15.35,44.2),observedPoint);
            return Task.FromResult(Resolve is null?Scopes.SingleOrDefault(s=>s.CaptainId==captainId):Resolve(captainId));
        }
    }
    private sealed class TrackingPort : ITrackingRepository
    {
        public Dictionary<Guid,LocationObservation> Rows {get;}=[];
        public List<Guid> Reads {get;}=[];
        public Task<LocationObservation?> GetLatestAsync(Guid captainId,CancellationToken ct)
        { Reads.Add(captainId); return Task.FromResult(Rows.GetValueOrDefault(captainId)); }
        public Task RequireWriteTransactionAsync(Guid captainId,CancellationToken ct)=>throw new NotSupportedException();
        public Task StoreLatestAsync(Guid captainId,LocationObservation observation,CancellationToken ct)=>throw new NotSupportedException();
    }
}
