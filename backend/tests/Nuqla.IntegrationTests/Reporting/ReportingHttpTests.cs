using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nuqla.Api.Http;
using Nuqla.Api.Reporting;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

// Real HTTP pipeline with the production handlers; authority/source ports are controlled,
// not evidence of production activation or real ID-02/TRP integration.
public sealed class ReportingHttpTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();
    private static readonly Guid Session = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026,12,13,4,0,0,TimeSpan.Zero);

    [Fact]
    public async Task Explicit_operation_selection_does_not_expose_unqualified_routes()
    {
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Testing"});
        builder.WebHost.UseTestServer();
        var ports=new Ports();
        builder.Services.AddSingleton<IReportScope>(ports);
        builder.Services.AddSingleton<IReportRows>(ports);
        builder.Services.AddReportingQuery();
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions,TestAuth>("test",_=>{});
        builder.Services.AddAuthorization();
        builder.Services.AddExceptionHandler<ApiExceptionHandler>();
        builder.Services.AddProblemDetails();
        await using var app=builder.Build();
        app.UseExceptionHandler();app.UseAuthentication();app.UseAuthorization();
        app.MapReportingOperations();
        Assert.Throws<ArgumentException>(()=>app.MapReportingOperations("queryReport","unknown"));
        Assert.Throws<ArgumentException>(()=>app.MapReportingOperations("queryReport","queryReport"));
        Assert.Throws<InvalidOperationException>(()=>app.MapReportingOperations("queryReport","getTripReport"));
        app.MapReportingOperations("queryReport");
        Assert.Throws<InvalidOperationException>(()=>app.MapReportingOperations("queryReport"));
        await app.StartAsync();
        using var client=app.GetTestClient();
        var input=new ReportRequest("trips",Now,Now.AddDays(1),ExportFormat:"csv");
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.PostAsJsonAsync("/api/v1/reports/query",input)).StatusCode);
        client.DefaultRequestHeaders.Authorization=new("Bearer","owner");
        Assert.Equal(HttpStatusCode.OK,(await client.PostAsJsonAsync("/api/v1/reports/query",input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await client.PostAsJsonAsync("/api/v1/reports/trips/summary",new ReportFilter(Now,Now.AddDays(1)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await client.PostAsJsonAsync("/api/v1/reports/exports",input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync("/api/v1/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Contract_routes_enforce_roles_permissions_session_filters_and_ownership()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        var ports = new Ports();
        builder.Services.AddSingleton<IReportRows>(ports);
        builder.Services.AddSingleton<ITripReportSource>(ports);
        builder.Services.AddSingleton<IOperationalReportSource>(ports);
        builder.Services.AddSingleton<IDashboardReportSource>(ports);
        builder.Services.AddSingleton(new ForecastPolicy(3,2,5000,10000,TimeSpan.FromMinutes(5)));
        builder.Services.AddSingleton<IReportScope>(ports);
        builder.Services.AddSingleton<IReportExportRepository>(ports);
        builder.Services.AddSingleton<IReportArtifactLinks>(ports);
        builder.Services.AddSingleton<IIdempotentCommand>(ports);
        builder.Services.AddSingleton<TimeProvider>(new Clock());
        builder.Services.AddScoped<ReportQueryService>();
        builder.Services.AddScoped<TripReportService>();
        builder.Services.AddScoped<OperationalReportService>();
        builder.Services.AddScoped<DashboardReportService>();
        builder.Services.AddScoped<ReportExportService>();
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuth>("test", _ => {});
        builder.Services.AddAuthorization();
        builder.Services.AddExceptionHandler<ApiExceptionHandler>();
        builder.Services.AddProblemDetails();
        await using var app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapReportingQueries();
        app.MapOperationalReports();
        app.MapReportingDashboard();
        app.MapReportingExports();
        await app.StartAsync();
        using var client = app.GetTestClient();
        var body = new ReportRequest("trips", Now, Now.AddDays(1), ExportFormat: "csv");
        const string query = "/api/v1/reports/query";
        const string exports = "/api/v1/reports/exports";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(query, body)).StatusCode);
        Login("rider");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(query, body)).StatusCode);
        Login("no-permission");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(query, body)).StatusCode);
        Login("bad-session");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(query, body)).StatusCode);
        Login("owner");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(query + "?limit=101", body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(query, body with { Kind = "invalid" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(query, body)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/reports/trips/summary",
            new ReportFilter(Now, Now.AddDays(1)))).StatusCode);
        var filter = new ReportFilter(Now, Now.AddDays(1), CityId: Guid.NewGuid());
        const string revenue = "/api/v1/reports/revenue/summary";
        const string payments = "/api/v1/reports/payments/summary";
        const string captains = "/api/v1/reports/captains/summary";
        const string riders = "/api/v1/reports/riders/summary";
        var money = Assert.IsType<RevenueReportSummary>(await (await client.PostAsJsonAsync(revenue, filter)).Content.ReadFromJsonAsync<RevenueReportSummary>());
        Assert.Equal(new Money(300,"YER"), money.GrossRevenue);
        Assert.Equal(6667, money.ElectronicBasisPoints);
        Assert.Equal(filter.CityId, ports.LastSelection!.CityId);
        var pay = Assert.IsType<PaymentReportSummary>(await (await client.PostAsJsonAsync(payments, filter)).Content.ReadFromJsonAsync<PaymentReportSummary>());
        Assert.Equal(6000, pay.SuccessBasisPoints);
        var cap = Assert.IsType<CaptainReportSummary>(await (await client.PostAsJsonAsync(captains, filter)).Content.ReadFromJsonAsync<CaptainReportSummary>());
        Assert.Equal(7500, cap.AverageAcceptanceBasisPoints);
        var rider = Assert.IsType<RiderReportSummary>(await (await client.PostAsJsonAsync(riders, filter)).Content.ReadFromJsonAsync<RiderReportSummary>());
        Assert.Equal(5000, rider.RetentionBasisPoints);
        ports.ChangedEvidence = true;
        foreach(var endpoint in new[]{revenue,payments,captains,riders})
            Assert.Equal(HttpStatusCode.ServiceUnavailable,(await client.PostAsJsonAsync(endpoint,filter)).StatusCode);
        ports.ChangedEvidence = false;
        ports.WrongSelection = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await client.PostAsJsonAsync(riders,filter)).StatusCode);
        ports.WrongSelection = false;
        Login("no-permission");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(revenue, filter)).StatusCode);
        Login("owner");
        ports.Unavailable = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync(revenue, filter)).StatusCode);
        ports.Unavailable = false;
        ports.RevokeAfterRead = true;
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(revenue, filter)).StatusCode);
        ports.RevokeAfterRead = false;
        ports.Allowed = true;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(exports, body)).StatusCode);
        using var create = new HttpRequestMessage(HttpMethod.Post, exports) { Content = JsonContent.Create(body) };
        create.Headers.Add("Idempotency-Key", "valid-test-key-0001");
        using var created = await client.SendAsync(create);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var job = Assert.IsType<ExportJob>(await created.Content.ReadFromJsonAsync<ExportJob>());
        Assert.Equal("queued", job.Status);
        Assert.Equal(1, ports.Commands);
        Login("other");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(exports + "/" + job.Id)).StatusCode);
        Login("owner");
        ports.Allowed = false;
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(exports + "/" + job.Id)).StatusCode);
        ports.Allowed = true;
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(exports + "/" + job.Id)).StatusCode);
        Assert.Equal(0, ports.LinkCalls);
        const string dashboard = "/api/v1/dashboard";
        const string analytics = "/api/v1/dashboard/analytics";
        const string forecast = "/api/v1/demand-forecast";
        const string events = "/api/v1/events";
        const string summary = "/api/v1/reports/summary";
        Login("no-permission");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(dashboard)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(events)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(forecast)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(analytics)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(summary,body)).StatusCode);
        Login("owner");
        var d = Assert.IsType<OperationsDashboard>(await client.GetFromJsonAsync<OperationsDashboard>(dashboard));
        Assert.Equal(2500,d.TripChangeBasisPoints);
        Assert.Equal(ports.City,d.CityId);
        var a = Assert.IsType<AnalyticsSummary>(await client.GetFromJsonAsync<AnalyticsSummary>(analytics+"?cityId="+ports.City));
        Assert.Equal(8000,a.CompletionBasisPoints);
        Assert.Equal(HttpStatusCode.BadRequest,(await client.GetAsync(analytics+"?from=2026-12-12T00:00:00Z")).StatusCode);
        var f = Assert.IsType<DemandForecast>(await client.GetFromJsonAsync<DemandForecast>(forecast+"?cityId="+ports.City));
        Assert.Equal(4,f.RecommendedCaptainCount);
        var page = Assert.IsType<LiveEventPage>(await client.GetFromJsonAsync<LiveEventPage>(events+"?limit=1"));
        Assert.Equal(1,Assert.Single(page.Items).Sequence);
        Assert.NotNull(page.NextCursor);
        Login("other");
        Assert.Equal(HttpStatusCode.BadRequest,(await client.GetAsync(events+"?limit=1&cursor="+Uri.EscapeDataString(page.NextCursor!))).StatusCode);
        Login("owner");
        var next = Assert.IsType<LiveEventPage>(await client.GetFromJsonAsync<LiveEventPage>(events+"?limit=1&cursor="+Uri.EscapeDataString(page.NextCursor!)));
        Assert.Equal(2,Assert.Single(next.Items).Sequence);
        Assert.Null(next.NextCursor);
        var report = Assert.IsType<ReportSummary>(await (await client.PostAsJsonAsync(summary,body)).Content.ReadFromJsonAsync<ReportSummary>());
        Assert.Equal("trips",report.Kind);
        Assert.Equal(body.From,report.From);
        ports.Unavailable = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await client.GetAsync(forecast)).StatusCode);
        ports.Unavailable = false;
        ports.Allowed = false;
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync(dashboard)).StatusCode);
        void Login(string token) => client.DefaultRequestHeaders.Authorization = new("Bearer", token);
    }

    [Fact]
    public async Task Private_gateway_requires_authentication_owner_and_current_scope_and_never_serves_inline()
    {
        var root=Path.Combine(Path.GetTempPath(),"nuqla-gateway-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var ports=new Ports();
            var job=new ReportExport(Owner,new("trips",Now.AddDays(-1),Now),"csv");
            job.Start();job.Complete(Now,Now.AddMinutes(5));ports.Add(job);
            var storage=new PrivateFileReportArtifacts(root);
            await storage.WriteAsync(job.ArtifactKey!,System.Text.Encoding.UTF8.GetBytes("private report"),default);
            var clock=new MutableClock();
            var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Testing"});
            builder.WebHost.UseTestServer();
            builder.Services.AddSingleton<IReportScope>(ports);
            builder.Services.AddSingleton<IReportExportRepository>(ports);
            builder.Services.AddSingleton<IPrivateReportArtifactReader>(storage);
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddReportingDownloadLinks(new Uri("https://reports.example.invalid"));
            builder.Services.AddScoped<ReportDownloadService>();
            builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions,TestAuth>("test",_=>{});
            builder.Services.AddAuthorization();
            builder.Services.AddExceptionHandler<ApiExceptionHandler>();
            builder.Services.AddProblemDetails();
            await using var app=builder.Build();
            app.UseExceptionHandler();app.UseAuthentication();app.UseAuthorization();
            app.MapReportingDownloadGateway();
            await app.StartAsync();
            using var client=app.GetTestClient();
            var links=app.Services.GetRequiredService<IReportArtifactLinks>();
            var locator=await links.CreateReadLinkAsync(job.ArtifactKey!,job.ExpiresAt!.Value,default);
            Assert.Equal("https://reports.example.invalid/private/report-exports/"+job.Id,locator.AbsoluteUri);
            Assert.DoesNotContain(Owner.ToString("N"),locator.AbsoluteUri);
            Assert.Empty(locator.Query);
            var path=locator.AbsolutePath;
            Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync(path)).StatusCode);
            Login("rider");Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync(path)).StatusCode);
            Login("no-permission");Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync(path)).StatusCode);
            Login("bad-session");Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync(path)).StatusCode);
            Login("other");Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync(path)).StatusCode);
            Login("owner");
            using(var response=await client.GetAsync(path))
            {
                Assert.Equal(HttpStatusCode.OK,response.StatusCode);
                Assert.Equal("private report",await response.Content.ReadAsStringAsync());
                Assert.Equal("text/csv",response.Content.Headers.ContentType!.MediaType);
                Assert.Equal("attachment",response.Content.Headers.ContentDisposition!.DispositionType);
                Assert.Contains(job.Id.ToString("N"),response.Content.Headers.ContentDisposition.FileName!);
                Assert.True(response.Headers.CacheControl!.NoStore);
                Assert.True(response.Headers.CacheControl.Private);
                Assert.Equal("nosniff",Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
                Assert.Equal("no-referrer",Assert.Single(response.Headers.GetValues("Referrer-Policy")));
            }
            ports.Allowed=false;Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync(path)).StatusCode);
            ports.Allowed=true;
            clock.Value=job.ExpiresAt.Value;
            Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync(path)).StatusCode);
            clock.Value=Now;
            await storage.DeleteAsync(job.ArtifactKey!,default);
            Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync(path)).StatusCode);
            void Login(string token)=>client.DefaultRequestHeaders.Authorization=new("Bearer",token);
        }
        finally {Directory.Delete(root,true);}
    }

    [Theory]
    [InlineData("http://example.invalid")]
    [InlineData("https://user:password@example.invalid")]
    [InlineData("https://example.invalid/path")]
    [InlineData("https://example.invalid/?query=1")]
    [InlineData("https://example.invalid/#fragment")]
    public void Gateway_rejects_unsafe_configured_origins(string origin)
    {
        Assert.Throws<ArgumentException>(()=>new AuthenticatedReportLinks(new Uri(origin)));
    }

    private sealed class MutableClock : TimeProvider
    {
        public DateTimeOffset Value {get;set;}=Now;
        public override DateTimeOffset GetUtcNow()=>Value;
    }

    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var token = Request.Headers.Authorization.ToString();
            if (token.Length == 0) return Task.FromResult(AuthenticateResult.NoResult());
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, (token == "Bearer other" ? Other : Owner).ToString()),
                new(ClaimTypes.Role, token == "Bearer rider" ? "rider" : "control"),
                new("sid", token == "Bearer bad-session" ? "invalid" : Session.ToString()) };
            if (token != "Bearer no-permission")
                claims.AddRange(new[] {"adm-01.queryReport","adm-01.getTripReport","adm-01.createExport","adm-01.getExport",
                    "adm-01.getRevenueReport","adm-01.getPaymentReport","adm-01.getCaptainReport","adm-01.getRiderReport",
                    "adm-01.getDashboard","adm-01.getAnalyticsSummary","adm-01.getDemandForecast","adm-01.listEvents","adm-01.getReportSummary"}
                    .Select(p => new Claim("permission",p)));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name)));
        }
    }
    private sealed class Ports : IReportRows, ITripReportSource, IOperationalReportSource, IDashboardReportSource, IReportScope, IReportExportRepository,
        IReportArtifactLinks, IIdempotentCommand
    {
        public Guid City { get; } = Guid.NewGuid();
        private readonly LiveEvent[] events = [
            new(Guid.NewGuid(),1,Now,"trip.changed",Guid.NewGuid(),1),
            new(Guid.NewGuid(),2,Now,"trip.changed",Guid.NewGuid(),2)];
        public Task<DashboardFacts?> DashboardAsync(AuthenticatedActor actor,CancellationToken ct) =>
            Task.FromResult<DashboardFacts?>(Unavailable?null:new(City,"City",Now,10,8,new(80,"YER"),new(100,"YER"),2,3,1,1,[],Fence(actor,"getDashboard")));
        public Task<AnalyticsFacts?> AnalyticsAsync(AuthenticatedActor actor,Guid? cityId,DateTimeOffset? from,DateTimeOffset? to,CancellationToken ct) =>
            Task.FromResult<AnalyticsFacts?>(Unavailable?null:new(City,10,8,1,10,7,2,30,40,4.5,[],null,null));
        public Task<ReportSummary?> SummaryAsync(AuthenticatedActor actor,ReportSelection selection,CancellationToken ct) =>
            Task.FromResult<ReportSummary?>(Unavailable?null:new(selection.Kind,[new("count",3,"count")],[],selection.From,selection.To));
        public Task<ForecastFacts?> ForecastAsync(AuthenticatedActor actor,Guid? cityId,CancellationToken ct) =>
            Task.FromResult<ForecastFacts?>(Unavailable?null:new(City,Now,
                [new(Guid.NewGuid(),"Zone",3,4,Now.AddHours(1),[6,8,8])],[],Now.AddHours(1),Now.AddHours(2),Fence(actor,"getDemandForecast")));
        public Task<IReadOnlyList<LiveEvent>?> EventsAsync(AuthenticatedActor actor,long after,int take,CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<LiveEvent>?>(Unavailable?null:events.Where(x=>x.Sequence>after).Take(take).ToArray());
        public Task<bool> IsCurrentAsync(AuthenticatedActor actor,string operation,Guid? cityId,CancellationToken ct) =>
            Task.FromResult(Allowed && (cityId is null || cityId==City));
        public Task<bool> IsSnapshotCurrentAsync(AuthenticatedActor actor,ReportCompositeFence fence,CancellationToken ct) =>
            Task.FromResult(Allowed && fence.CityId==City && fence.ActorId==actor.Id && fence.SessionId==actor.SessionId);
        private ReportCompositeFence Fence(AuthenticatedActor actor,string operation) => new(operation,actor.Id,actor.SessionId,City,null,
            operation=="getDashboard" ? [new("trips",1),new("finance",2),new("fleet",3),new("alerts",4),new("captainReviews",5)]
            : [new("fleet",3),new("history",6)]);
        public bool Allowed { get; set; } = true;
        public bool Unavailable { get; set; }
        public bool RevokeAfterRead { get; set; }
        public ReportSelection? LastSelection { get; private set; }
        public Task<OperationalReportSnapshot<RevenueFacts>?> RevenueAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct)
        {
            LastSelection = selection;
            if (RevokeAfterRead) Allowed = false;
            return Task.FromResult<OperationalReportSnapshot<RevenueFacts>?>(Unavailable ? null : new(new("YER",300,60,240,0,100,200),OperationalFence(actor,"getRevenueReport",selection,"finance")));
        }
        public Task<OperationalReportSnapshot<PaymentFacts>?> PaymentsAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct) =>
            Task.FromResult<OperationalReportSnapshot<PaymentFacts>?>(new(new("YER",10,6,2,2,0,0),OperationalFence(actor,"getPaymentReport",selection,"finance")));
        public Task<OperationalReportSnapshot<CaptainFacts>?> CaptainsAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct) =>
            Task.FromResult<OperationalReportSnapshot<CaptainFacts>?>(new(new(2,15000,2,0,2,8,2,120,2),OperationalFence(actor,"getCaptainReport",selection,"dispatch","duty","ratings")));
        public Task<OperationalReportSnapshot<RiderFacts>?> RidersAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct) =>
            Task.FromResult<OperationalReportSnapshot<RiderFacts>?>(new(new(3,1,4,2,6,0),OperationalFence(actor,"getRiderReport",selection,"identity","support","trips")));
        public bool ChangedEvidence {get;set;}
        public bool WrongSelection {get;set;}
        private OperationalReportFence OperationalFence(AuthenticatedActor actor,string operation,ReportSelection selection,params string[] sources) =>
            new(operation,actor.Id,actor.SessionId,
                WrongSelection ? new ReportSelection(selection.Kind,selection.From,selection.To,cityId:Guid.NewGuid()) : selection,
                sources.Select(x=>new OperationalSourceEvidence(x,"revision-"+x)).ToArray());
        public Task<bool> IsOperationalSnapshotCurrentAsync(AuthenticatedActor actor,OperationalReportFence fence,CancellationToken ct) =>
            Task.FromResult(Allowed && !ChangedEvidence && fence.ActorId==actor.Id && fence.SessionId==actor.SessionId);
        public int Commands { get; private set; }
        public int LinkCalls { get; private set; }
        private readonly List<ReportExport> jobs = [];
        public Task<bool> AllowsAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct) => Task.FromResult(Allowed);
        public Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor, string operation, ReportSelection selection,
            Guid? after, int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<ReportRow>>([]);
        public Task<TripReportData?> ReadAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct) =>
            Task.FromResult<TripReportData?>(new TripReportData([], "YER",OperationalFence(actor,"getTripReport",selection,"finance","trips")));
        public Task<bool> IsTripSnapshotCurrentAsync(AuthenticatedActor actor,OperationalReportFence fence,CancellationToken ct)=>IsOperationalSnapshotCurrentAsync(actor,fence,ct);
        public void Add(ReportExport export) => jobs.Add(export);
        public Task<ReportExport?> FindOwnedAsync(Guid ownerId, Guid id, CancellationToken ct) =>
            Task.FromResult(jobs.SingleOrDefault(x => x.Id == id && x.OwnerId == ownerId));
        public Task<Uri> CreateReadLinkAsync(string artifactKey, DateTimeOffset expiresAt, CancellationToken ct)
        { LinkCalls++; return Task.FromResult(new Uri("https://private.example.test/report")); }
        public Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload,
            string resourceLock, Func<Task<T>> execute, CancellationToken ct) { Commands++; return execute(); }
    }
}
