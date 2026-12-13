using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Nuqla.Api.Composition;
using Nuqla.Api.Geography;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Geography;

// Test-only persisted approval and audit stand-ins; not an ID-02/ADM-02 implementation.
// Actual sessions, HTTP routes, zone rows, idempotency records and transaction rollback.
public sealed class ScopedZoneAdministrationHttpTests
{
    private static readonly WireValidator Wire=WireValidator.FromEmbeddedContract();

    [PostgresFact]
    public async Task Scoped_http_approval_replay_and_audit_are_atomic()
    {
        var raw=Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs=new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test",cs.Database??"",StringComparison.Ordinal);
        cs.Database="nuqla_zone_admin_"+Guid.NewGuid().ToString("N")+"_test";
        void Configure(DbContextOptionsBuilder o)
        {
            NuqlaDbContext.Configure(o,cs.ConnectionString);
        }
        var options=new DbContextOptionsBuilder<NuqlaDbContext>();
        Configure(options);
        await using var setup=new NuqlaDbContext(options.Options);
        var created=false;
        try
        {
            // The shared development baseline now contains the real serial
            // migration chain. Exercise that chain rather than EnsureCreated.
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created=true;
            await DatabaseMigrator.MigrateAsync(setup);
            await DatabaseMigrator.MigrateAsync(setup);
            Assert.False(setup.Database.HasPendingModelChanges());
            Assert.Empty(await setup.Database.GetPendingMigrationsAsync());
            var applied=(await setup.Database.GetAppliedMigrationsAsync()).ToArray();
            Assert.Contains("20261213042816_GeographyStorage",applied);
            Assert.Contains("20261213054144_ReportingStorage",applied);
            await setup.Database.ExecuteSqlRawAsync("""
                CREATE TABLE geography.test_zone_approvals(
                    id uuid PRIMARY KEY, digest text NOT NULL, requester uuid NOT NULL,
                    approver uuid NOT NULL, consumed boolean NOT NULL DEFAULT false);
                CREATE TABLE geography.test_zone_audits(
                    id uuid PRIMARY KEY, proposal uuid UNIQUE NOT NULL REFERENCES geography.test_zone_approvals(id),
                    zone uuid NOT NULL, digest text NOT NULL);
                """);
            var state=new State();
            var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Testing"});
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Nuqla"]=cs.ConnectionString;
            builder.AddNuqla();
            builder.Services.AddDbContext<NuqlaDbContext>(Configure);
            builder.Services.AddGeographyTracking(new Nuqla.Domain.Geography.LocationAcceptancePolicy(TimeSpan.FromMinutes(2),TimeSpan.Zero,100));
            builder.Services.AddScopedZoneAdministration<Authority>();
            builder.Services.AddSingleton(state);
            await using var app=builder.Build();
            app.UseExceptionHandler();
            app.UseRouting();
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();
            app.MapScopedZoneAdministration();
            await app.StartAsync();

            var admin=await Seed(app,"control","map-01.listZones","map-01.createZone","map-01.updateZone");
            var requester=await Seed(app,"control","map-01.listZones");
            var rider=await Seed(app,"rider");
            state.Approver=admin.ActorId;
            using var client=app.GetTestClient();
            var input=new ZoneInput("Approved zone",[new(15,44),new(15,45),new(16,45),new(16,44)],true,state.City,10000);
            var template=new Zone(Guid.NewGuid(),input.Name,input.Polygon,input.Enabled,1,input.CityId,input.PriceMultiplierBasisPoints);
            var digest=ScopedZoneAdministrationService.ComputeDigest("createZone",null,template);
            var proposal=Guid.NewGuid();
            await setup.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO geography.test_zone_approvals(id,digest,requester,approver) VALUES({proposal},{digest},{requester.ActorId},{admin.ActorId})");
            var key=Guid.NewGuid().ToString("N");
            const string path="/api/v1/zones";
            await Expect(client,HttpMethod.Get,path,null,HttpStatusCode.Unauthorized);
            await Expect(client,HttpMethod.Get,path,rider.AccessToken,HttpStatusCode.Forbidden);
            await Expect(client,HttpMethod.Get,path+"?cityId="+Guid.NewGuid(),admin.AccessToken,HttpStatusCode.Forbidden);
            await Expect(client,HttpMethod.Post,path,admin.AccessToken,HttpStatusCode.Forbidden,input with{PriceMultiplierBasisPoints=11000},key);
            Assert.Equal(0,await Count(setup,"test_zone_audits"));

            // The authority stages real SQL consumption/audit, then returns an
            // invalid receipt. Transaction rollback must undo both staged rows.
            state.InvalidReceipt=true;
            await Expect(client,HttpMethod.Post,path,admin.AccessToken,HttpStatusCode.Forbidden,input,key);
            Assert.Equal(0,await Count(setup,"test_zone_audits"));
            Assert.Equal(0,await setup.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM geography.test_zone_approvals WHERE consumed").SingleAsync());
            state.InvalidReceipt=false;

            using var response=await Send(client,HttpMethod.Post,path,admin.AccessToken,input,key);
            response.EnsureSuccessStatusCode();
            var zone=Wire.Decode<Zone>(await response.Content.ReadAsStringAsync());
            Assert.Equal("\"1\"",response.Headers.ETag?.Tag);
            using var replay=await Send(client,HttpMethod.Post,path,admin.AccessToken,input,key);
            replay.EnsureSuccessStatusCode();
            Assert.Equal(zone.Id,Wire.Decode<Zone>(await replay.Content.ReadAsStringAsync()).Id);
            await Expect(client,HttpMethod.Post,path,admin.AccessToken,HttpStatusCode.Conflict,input with{Name="Changed"},key);
            await Expect(client,HttpMethod.Post,path,admin.AccessToken,HttpStatusCode.Forbidden,input,Guid.NewGuid().ToString("N"));
            Assert.Equal(1,await Count(setup,"test_zone_audits"));

            var nextInput=input with{Enabled=false};
            var updateDigest=ScopedZoneAdministrationService.ComputeDigest("updateZone",zone,zone with{Enabled=false,Version=2});
            var updateProposal=Guid.NewGuid();
            await setup.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO geography.test_zone_approvals(id,digest,requester,approver) VALUES({updateProposal},{updateDigest},{requester.ActorId},{admin.ActorId})");
            using var updated=await Send(client,HttpMethod.Put,path+"/"+zone.Id,admin.AccessToken,nextInput,version:1);
            updated.EnsureSuccessStatusCode();
            Assert.False(Wire.Decode<Zone>(await updated.Content.ReadAsStringAsync()).Enabled);
            Assert.Equal("\"2\"",updated.Headers.ETag?.Tag);
            await Expect(client,HttpMethod.Put,path+"/"+zone.Id,admin.AccessToken,HttpStatusCode.PreconditionFailed,nextInput,version:1);
            Assert.Equal(2,await Count(setup,"test_zone_audits"));
            using var list=await Send(client,HttpMethod.Get,path,admin.AccessToken);
            list.EnsureSuccessStatusCode();
            Assert.True(list.Headers.CacheControl?.NoStore);
            Assert.Equal(zone.Id,Assert.Single(Wire.Decode<ZonePage>(await list.Content.ReadAsStringAsync()).Items).Id);

            state.Revoked=true;
            await Expect(client,HttpMethod.Post,path,admin.AccessToken,HttpStatusCode.Forbidden,input,key);
            await Expect(client,HttpMethod.Get,path,admin.AccessToken,HttpStatusCode.Forbidden);
            Assert.Equal(2,await Count(setup,"test_zone_audits"));
        }
        finally{if(created)await setup.Database.EnsureDeletedAsync();}
    }

    private static Task<int> Count(NuqlaDbContext db,string table)=>table=="test_zone_audits"
        ?db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM geography.test_zone_audits").SingleAsync()
        :throw new ArgumentException(nameof(table));
    private static async Task<Session> Seed(WebApplication app,string role,params string[] permissions)
    {
        await using var scope=app.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var account=new UserAccount(Guid.NewGuid(),IdentityTestHost.Phone(),role,DateTimeOffset.UtcNow);
        if(role=="control")account.SetPermissions(permissions);
        db.Add(account);
        var session=scope.ServiceProvider.GetRequiredService<SessionService>().Create(account);
        await db.SaveChangesAsync();
        return session;
    }
    private static async Task<HttpResponseMessage> Send(HttpClient client,HttpMethod method,string path,string? token,
        object? body=null,string? key=null,long? version=null)
    {
        using var req=new HttpRequestMessage(method,path);
        if(token is not null)req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        if(body is not null)req.Content=JsonContent.Create(body);
        if(key is not null)req.Headers.Add("Idempotency-Key",key);
        if(version.HasValue)req.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version.Value}\""));
        return await client.SendAsync(req);
    }
    private static async Task Expect(HttpClient client,HttpMethod method,string path,string? token,HttpStatusCode expected,
        object? body=null,string? key=null,long? version=null)
    {
        using var response=await Send(client,method,path,token,body,key,version);
        Assert.Equal(expected,response.StatusCode);
    }

    public sealed class State
    {
        public Guid City{get;}=Guid.NewGuid();
        public Guid Approver;
        public bool InvalidReceipt,Revoked;
    }
    public sealed class Authority(NuqlaDbContext db,State state):IZoneAdministrationAuthority
    {
        public Task<ZoneAdministrationScope?> ReadScopeAsync(AuthenticatedActor actor,string operation,CancellationToken ct)=>
            Task.FromResult<ZoneAdministrationScope?>(actor.Id==state.Approver&&!state.Revoked?new(1,[state.City]):null);
        public async Task<ZoneApprovalReceipt?> StageApprovedChangeAsync(AuthenticatedActor actor,ZoneAdministrationChange change,CancellationToken ct)
        {
            Assert.NotNull(db.Database.CurrentTransaction);
            var rows=await db.Database.SqlQuery<ApprovalRow>($"""
                SELECT id AS "Id", requester AS "Requester" FROM geography.test_zone_approvals
                WHERE digest={change.Digest} AND approver={actor.Id} AND NOT consumed
                """).ToListAsync(ct);
            if(rows.Count!=1)return null;
            var row=rows[0];
            Assert.Equal(1,await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE geography.test_zone_approvals SET consumed=true WHERE id={row.Id} AND NOT consumed",ct));
            var audit=Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO geography.test_zone_audits(id,proposal,zone,digest) VALUES({audit},{row.Id},{change.After.Id},{change.Digest})",ct);
            return new(row.Id,row.Requester,actor.Id,change.Digest,DateTimeOffset.UtcNow.AddMinutes(1),state.InvalidReceipt?Guid.Empty:audit);
        }
        public sealed class ApprovalRow
        {
            public Guid Id{get;set;}
            public Guid Requester{get;set;}
        }
    }
}
