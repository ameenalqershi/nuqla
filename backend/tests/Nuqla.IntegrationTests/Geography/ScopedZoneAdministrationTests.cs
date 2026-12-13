using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.IntegrationTests.Geography;

public sealed class ScopedZoneAdministrationTests
{
    private static readonly DateTimeOffset Now=new(2026,12,13,4,0,0,TimeSpan.Zero);
    private static readonly AuthenticatedActor Admin=new(Guid.NewGuid(),Guid.NewGuid(),"control",
        ["map-01.listZones","map-01.createZone","map-01.updateZone"]);
    private static readonly Guid City=Guid.NewGuid();
    private static ZoneInput Input(Guid city)=>new("Approved zone",[new(15,44),new(15,45),new(16,45),new(16,44)],true,city,10000);
    private static ServiceZone Row(int id,Guid city)=>new(new Guid(id,0,0,new byte[8]),city,"Test",
        [new(15,44),new(15,45),new(16,45),new(16,44)],true,10000);
    private static ScopedZoneAdministrationService Service(Repo repo,Authority authority,Work work)=>
        new(repo,work,new Commands(),authority,new Clock());

    [Fact]
    public async Task Scope_is_applied_before_global_keyset_page()
    {
        var second=Guid.NewGuid();
        var hidden=Guid.NewGuid();
        var repo=new Repo(Row(1,City),Row(2,hidden),Row(3,second),Row(4,City));
        var auth=new Authority{Scope=new(1,[City,second])};
        var service=Service(repo,auth,new Work());
        var first=await service.ListAsync(Admin,null,null,2,default);
        Assert.Equal(new[]{Row(1,City).Id,Row(3,second).Id},first.Items.Select(x=>x.Id));
        Assert.NotNull(first.NextCursor);
        var page=await service.ListAsync(Admin,null,first.NextCursor,2,default);
        Assert.Equal(Row(4,City).Id,Assert.Single(page.Items).Id);
        Assert.Null(page.NextCursor);
        Assert.DoesNotContain(hidden,repo.ReadCities);
        Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>service.ListAsync(Admin,hidden,null,10,default))).Status);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("self")]
    [InlineData("other-approver")]
    [InlineData("digest")]
    [InlineData("expired")]
    [InlineData("no-audit")]
    public async Task Invalid_approval_never_mutates_zone(string error)
    {
        var repo=new Repo();
        var authority=new Authority{Fault=error};
        var work=new Work();
        var service=Service(repo,authority,work);
        Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>service.CreateAsync(Admin,Input(City),"test-key-123456789",default))).Status);
        Assert.Empty(repo.Rows);
        Assert.Equal(0,work.Commits);
    }

    [Fact]
    public async Task Approval_binds_exact_canonical_command_and_expected_version()
    {
        var repo=new Repo();
        var auth=new Authority();
        var work=new Work();
        var service=Service(repo,auth,work);
        var created=await service.CreateAsync(Admin,Input(City),"test-key-123456789",default);
        var first=Assert.Single(auth.Changes);
        Assert.Null(first.Before);
        Assert.Equal(created.Id,first.After.Id);
        Assert.Equal(first.Digest,ScopedZoneAdministrationService.ComputeDigest("createZone",null,created with{Id=Guid.NewGuid()}));
        var changed=await service.UpdateAsync(Admin,created.Id,Input(City) with{PriceMultiplierBasisPoints=11000},1,default);
        Assert.Equal(2,changed.Version);
        Assert.Equal(1,work.Commits);
        var update=auth.Changes.Last();
        Assert.Equal(created.Version,update.Before!.Version);
        Assert.Equal(11000,update.After.PriceMultiplierBasisPoints);
        Assert.NotEqual(update.Digest,ScopedZoneAdministrationService.ComputeDigest("updateZone",created,
            changed with{PriceMultiplierBasisPoints=12000}));
        Assert.Equal(412,(await Assert.ThrowsAsync<AppFault>(()=>service.UpdateAsync(Admin,created.Id,Input(City),1,default))).Status);
        Assert.Equal(2,auth.Changes.Count);
    }

    [Fact]
    public async Task Scope_revocation_during_approval_fails_before_write()
    {
        var repo=new Repo(Row(1,City));
        var auth=new Authority{OnApprove=a=>a.Scope=new(2,[])};
        var work=new Work();
        Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Service(repo,auth,work)
            .UpdateAsync(Admin,Row(1,City).Id,Input(City) with{Enabled=false},1,default))).Status);
        Assert.True(Assert.Single(repo.Rows.Values).Enabled);
        Assert.Equal(0,work.Commits);
    }

    [Fact]
    public async Task Old_and_new_city_scope_required_and_no_session_means_no_lookup()
    {
        var hidden=Guid.NewGuid();
        var repo=new Repo(Row(1,hidden));
        var auth=new Authority();
        var service=Service(repo,auth,new Work());
        Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>service.ListAsync(Admin with{SessionId=Guid.Empty},null,null,10,default))).Status);
        Assert.Equal(0,auth.Reads);
        Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(()=>service.UpdateAsync(Admin,Row(1,hidden).Id,Input(City),1,default))).Status);
        Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>service.CreateAsync(Admin,Input(hidden),"test-key-123456789",default))).Status);
        Assert.Empty(auth.Changes);
    }

    private sealed class Clock:TimeProvider{public override DateTimeOffset GetUtcNow()=>Now;}
    private sealed class Authority:IZoneAdministrationAuthority
    {
        public ZoneAdministrationScope Scope{get;set;}=new(1,[City]);
        public string? Fault{get;init;}
        public Action<Authority>? OnApprove{get;init;}
        public int Reads{get;private set;}
        public List<ZoneAdministrationChange> Changes{get;}=[];
        public Task<ZoneAdministrationScope?> ReadScopeAsync(AuthenticatedActor actor,string operation,CancellationToken ct)
        {Reads++;return Task.FromResult<ZoneAdministrationScope?>(Scope);}
        public Task<ZoneApprovalReceipt?> StageApprovedChangeAsync(AuthenticatedActor actor,ZoneAdministrationChange change,CancellationToken ct)
        {
            Changes.Add(change);
            OnApprove?.Invoke(this);
            var receipt=new ZoneApprovalReceipt(Guid.NewGuid(),Guid.NewGuid(),actor.Id,change.Digest,Now.AddMinutes(1),Guid.NewGuid());
            return Task.FromResult<ZoneApprovalReceipt?>(Fault switch
            {
                "missing"=>null,"self"=>receipt with{RequesterId=actor.Id},
                "other-approver"=>receipt with{ApproverId=Guid.NewGuid()},
                "digest"=>receipt with{Digest="wrong"},"expired"=>receipt with{ExpiresAt=Now},
                "no-audit"=>receipt with{AuditId=Guid.Empty},_=>receipt
            });
        }
    }
    private sealed class Repo(params ServiceZone[] rows):IZoneRepository
    {
        public Dictionary<Guid,ServiceZone> Rows{get;}=rows.ToDictionary(r=>r.Id);
        public List<Guid> ReadCities{get;}=[];
        public Task<IReadOnlyList<ServiceZone>> ListAsync(Guid? city,Guid? after,int take,CancellationToken ct)
        {
            Assert.NotNull(city);
            ReadCities.Add(city.Value);
            return Task.FromResult<IReadOnlyList<ServiceZone>>(Rows.Values.Where(x=>x.CityId==city&&(!after.HasValue||x.Id.CompareTo(after.Value)>0)).OrderBy(x=>x.Id).Take(take).ToArray());
        }
        public Task<ServiceZone?> GetAsync(Guid id,CancellationToken ct)=>Task.FromResult(Rows.GetValueOrDefault(id));
        public void Add(ServiceZone z)=>Rows.Add(z.Id,z);
        public void Replace(ServiceZone z)=>Rows[z.Id]=z;
    }
    private sealed class Commands:IIdempotentCommand
    {
        public Task<T> ExecuteAsync<T>(Guid actor,string operation,string key,object payload,string resourceLock,Func<Task<T>> execute,CancellationToken ct)
        {Assert.Equal(ZoneCatalogTransaction.LockKey,resourceLock);return execute();}
    }
    private sealed class Work:IUnitOfWork
    {
        public int Commits{get;private set;}
        public Task<IWorkTransaction> BeginAsync(string key,CancellationToken ct)
        {Assert.Equal(ZoneCatalogTransaction.LockKey,key);return Task.FromResult<IWorkTransaction>(new Tx(this));}
        public Task SaveAsync(CancellationToken ct)=>throw new NotSupportedException();
        private sealed class Tx(Work owner):IWorkTransaction
        {public Task CommitAsync(CancellationToken ct){owner.Commits++;return Task.CompletedTask;}public ValueTask DisposeAsync()=>ValueTask.CompletedTask;}
    }
}
