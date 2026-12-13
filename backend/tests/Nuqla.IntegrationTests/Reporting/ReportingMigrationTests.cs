using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Nuqla.Api.Composition;
using Nuqla.Api.Reporting;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class ReportingMigrationTests
{
    private const string Previous = "20261213052522_SupportStorage";
    private static readonly DateTimeOffset Now = new(2026,12,13,5,0,0,TimeSpan.Zero);
    private const string Exports = "/api/v1/reports/exports";

    [Fact]
    public void ReportingStorage_follows_support_and_snapshot_matches()
    {
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options,"Host=localhost;Database=nuqla_test;Username=nuqla_test");
        using var db = new NuqlaDbContext(options.Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations,m=>m.EndsWith("_ReportingStorage",StringComparison.Ordinal));
        Assert.True(index>0);
        Assert.Equal(Previous,migrations[index-1]);
        Assert.Contains(db.Model.GetEntityTypes(),e=>e.GetSchema()=="reporting" && e.GetTableName()=="exports");
    }

    [PostgresFact]
    public async Task Upgrade_preserves_support_and_qualifies_real_session_export_lifecycle()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var pg = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test",pg.Database ?? "",StringComparison.Ordinal);
        pg.Database = "nuqla_adm01_"+Guid.NewGuid().ToString("N")+"_test";
        var created = false;
        var root = Path.Combine(Path.GetTempPath(),"nuqla-report-migration-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var clock = new Clock();
        var files = new PrivateFileReportArtifacts(root);
        var policy = new TestScope();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Testing"});
        builder.WebHost.UseTestServer();
        builder.Configuration["ConnectionStrings:Nuqla"]=pg.ConnectionString;
        builder.Configuration["Identity:OtpHashKey"]="isolated-reporting-migration-test";
        builder.AddNuqla();
        builder.Services.RemoveAll<TimeProvider>();
        builder.Services.AddSingleton<TimeProvider>(clock);
        builder.Services.AddScoped<IReportExportRepository>(s=>new ReportExportRepository(s.GetRequiredService<NuqlaDbContext>()));
        builder.Services.AddScoped<IReportExportQueue>(s=>new ReportExportQueue(s.GetRequiredService<NuqlaDbContext>()));
        builder.Services.AddScoped<IExpiredReportArtifacts>(s=>new ExpiredReportArtifacts(s.GetRequiredService<NuqlaDbContext>()));
        builder.Services.AddScoped<ReportIdentityAuthority>(s=>new(s.GetRequiredService<NuqlaDbContext>(),clock));
        builder.Services.AddScoped<IReportSessionAuthority>(s=>s.GetRequiredService<ReportIdentityAuthority>());
        builder.Services.AddScoped<IReportExportAuthority>(s=>s.GetRequiredService<ReportIdentityAuthority>());
        builder.Services.AddSingleton<IReportDataScope>(policy);
        builder.Services.AddScoped<IReportScope,ReportSessionScope>();
        builder.Services.AddSingleton<IReportRows,newRows>();
        builder.Services.AddSingleton<IReportArtifactLinks,TestLinks>();
        builder.Services.AddSingleton<IPrivateReportArtifacts>(files);
        builder.Services.AddSingleton<IPrivateReportArtifactDeletion>(files);
        builder.Services.AddSingleton<IPrivateReportArtifactReader>(files);
        builder.Services.AddScoped<ReportExportService>();
        builder.Services.AddScoped<ReportExportWorker>();
        builder.Services.AddScoped<ReportArtifactRetention>();
        builder.Services.AddScoped<ReportDownloadService>();
        await using var app = builder.Build();
        app.UseExceptionHandler();app.UseStatusCodePages();app.UseRouting();app.UseAuthentication();app.UseAuthorization();
        app.MapReportingExports();
        try
        {
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                created=true;
                await db.GetService<IMigrator>().MigrateAsync(Previous);
                var rider=new UserAccount(Guid.NewGuid(),"+967700000003","rider",Now);
                var ticket=new SupportTicket(rider.Id,TicketRequesterRole.Rider,"Preserved support","general","prior",Now);
                db.AddRange(rider,ticket);
                await db.SaveChangesAsync();
                await DatabaseMigrator.MigrateAsync(db);
                await DatabaseMigrator.MigrateAsync(db);
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.Equal(db.Database.GetMigrations().ToArray(),(await db.Database.GetAppliedMigrationsAsync()).ToArray());
                db.ChangeTracker.Clear();
                Assert.NotNull(await db.Set<UserAccount>().FindAsync(rider.Id));
                Assert.Equal("Preserved support",(await db.Set<SupportTicket>().FindAsync(ticket.Id))!.Subject);
            }
            await app.StartAsync();
            using var owner=app.GetTestClient();
            using var other=app.GetTestClient();
            using var unauthorized=app.GetTestClient();
            Assert.Equal(HttpStatusCode.Unauthorized,(await unauthorized.GetAsync(Exports+"/"+Guid.NewGuid())).StatusCode);
            var actor=await Seed(app,owner,true);
            await Seed(app,other,true);
            await Seed(app,unauthorized,false);
            var input=new ReportRequest("trips",Now.AddDays(-1),Now,ExportFormat:"csv");
            Assert.Equal(HttpStatusCode.Forbidden,(await Create(unauthorized,input,"valid-key-0000000")).StatusCode);
            var job=await Read<ExportJob>(await Create(owner,input,"valid-key-0000001"));
            Assert.Equal("queued",job.Status);
            Assert.Equal(job.Id,(await Read<ExportJob>(await Create(owner,input,"valid-key-0000001"))).Id);
            Assert.Equal(HttpStatusCode.Conflict,(await Create(owner,input with{ExportFormat="pdf"},"valid-key-0000001")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync(Exports+"/"+job.Id)).StatusCode);
            await using(var scope=app.Services.CreateAsyncScope())
            {
                Assert.True(await scope.ServiceProvider.GetRequiredService<ReportExportWorker>().RunNextCsvAsync(default));
            }
            var ready=await Read<ExportJob>(await owner.GetAsync(Exports+"/"+job.Id));
            Assert.Equal("ready",ready.Status);
            Assert.NotNull(ready.ExpiresAt);
            Assert.NotNull(ready.DownloadUrl);
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var identity=scope.ServiceProvider.GetRequiredService<IReportExportAuthority>();
                var live=Assert.IsType<AuthenticatedActor>(await identity.ResolveAsync(actor,default));
                var download=await scope.ServiceProvider.GetRequiredService<ReportDownloadService>().OpenAsync(live,job.Id,default);
                await using var stream=download.Content;
                using var reader=new StreamReader(stream);
                Assert.Contains("metric",await reader.ReadToEndAsync());
            }
            policy.Allowed=false;
            Assert.Equal(HttpStatusCode.Forbidden,(await owner.GetAsync(Exports+"/"+job.Id)).StatusCode);
            policy.Allowed=true;
            // Session expiry is independent from retention. The worker and download were
            // qualified using a live session; retention operates on expired metadata.
            clock.Value=ready.ExpiresAt!.Value;
            await using(var scope=app.Services.CreateAsyncScope())
            {
                Assert.Equal(1,await scope.ServiceProvider.GetRequiredService<ReportArtifactRetention>().SweepAsync(10,default));
                Assert.Equal(0,await scope.ServiceProvider.GetRequiredService<ReportArtifactRetention>().SweepAsync(10,default));
                var export=Assert.IsType<ReportExport>(await scope.ServiceProvider.GetRequiredService<IReportExportRepository>().FindOwnedAsync(actor,job.Id,default));
                Assert.NotNull(export.ArtifactDeletedAt);
                Assert.Null(await files.OpenAsync(export.ArtifactKey!,default));
            }
        }
        finally
        {
            await app.StopAsync();
            if(created)
            {
                var options=new DbContextOptionsBuilder<NuqlaDbContext>();
                NuqlaDbContext.Configure(options,pg.ConnectionString);
                await using var db=new NuqlaDbContext(options.Options);
                await db.Database.EnsureDeletedAsync();
            }
            Directory.Delete(root,true);
        }
    }

    private static async Task<Guid> Seed(WebApplication app,HttpClient client,bool allowed)
    {
        await using var scope=app.Services.CreateAsyncScope();
        var repo=scope.ServiceProvider.GetRequiredService<IIdentityRepository>();
        var account=new UserAccount(Guid.NewGuid(),"admin:"+Guid.NewGuid().ToString("N")[..12],"control",Now);
        if(allowed)account.SetPermissions(["adm-01.createExport","adm-01.getExport"]);
        repo.Add(account);
        var session=scope.ServiceProvider.GetRequiredService<SessionService>().Create(account);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveAsync(default);
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",session.AccessToken);
        return account.Id;
    }
    private static async Task<HttpResponseMessage> Create(HttpClient client,ReportRequest body,string key)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,Exports){Content=JsonContent.Create(body,options:ContractJson.CreateOptions())};
        request.Headers.Add("Idempotency-Key",key);
        return await client.SendAsync(request);
    }
    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var json=await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode,$"{response.StatusCode}: {json}");
        return WireValidator.FromEmbeddedContract().Decode<T>(json);
    }
    private sealed class Clock:TimeProvider
    {
        public DateTimeOffset Value=Now;
        public override DateTimeOffset GetUtcNow()=>Value;
    }
    private sealed class TestScope:IReportDataScope
    {
        public bool Allowed=true;
        public Task<bool> AllowsAsync(AuthenticatedActor actor,string operation,ReportSelection selection,CancellationToken ct)=>Task.FromResult(Allowed && selection.Kind=="trips");
    }
    private sealed class newRows:IReportRows
    {
        private readonly ReportRow row=new(Guid.NewGuid(),"test row",[new Metric("count",1,"count")]);
        public Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor,ReportSelection selection,Guid? after,int take,CancellationToken ct)=>
            Task.FromResult<IReadOnlyList<ReportRow>>(after is null?[row]:[]);
    }
    private sealed class TestLinks:IReportArtifactLinks
    {
        public Task<Uri> CreateReadLinkAsync(string artifactKey,DateTimeOffset expiresAt,CancellationToken ct)=>Task.FromResult(new Uri("https://example.invalid/private/report"));
    }
}
