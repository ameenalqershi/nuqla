using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Persistence.Configurations;
using Npgsql;
using Nuqla.Api.Http;
using Nuqla.Api.Composition;
using Nuqla.Application.Identity;
using Nuqla.Domain.Identity;
using Nuqla.Api.Promotions;
using Nuqla.Api.Pricing;
using Nuqla.Application.Common;
using Nuqla.Application.Promotions;
using Nuqla.Application.Pricing;
using Nuqla.Domain.Pricing;
using StoredFareQuote = Nuqla.Domain.Pricing.FareQuote;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Promotions;

namespace Nuqla.IntegrationTests.Promotions;

// Real HTTP pipeline and production handlers/authorization/DTOs; controlled application ports.
// Not an assertion that the production Program or database migration has been activated.
public sealed class PromotionHttpTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Rider = Guid.NewGuid();
    private static readonly Guid Captain = Guid.NewGuid();
    private static readonly Guid Staff = Guid.NewGuid();
    private static readonly Guid Session = Guid.NewGuid();
    private static readonly Guid Quote = Guid.NewGuid();
    private static readonly Guid Campaign = Guid.NewGuid();
    private static readonly Guid City = Guid.NewGuid(), Zone = Guid.NewGuid();
    private static PromotionInput Input => new("CODE", "Offer", Now.AddDays(-1), Now.AddDays(1),
        true, "percentage", "all", City, 5000);
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }

    // Test-only identities, never registered by production composition.
    private sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var token = Request.Headers.Authorization.ToString();
            var (id, role, permissions) = token switch
            {
                "Bearer rider" => (Rider, "rider", Array.Empty<string>()),
                "Bearer bad-session" => (Rider, "rider", Array.Empty<string>()),
                "Bearer captain" => (Captain, "captain", Array.Empty<string>()),
                "Bearer staff-read" => (Staff, "control", new[] { "eng-01.listPromotions" }),
                "Bearer staff-write" => (Staff, "control", new[] { "eng-01.listPromotions", "eng-01.createPromotion", "eng-01.updatePromotion" }),
                _ => (Guid.Empty, "", Array.Empty<string>())
            };
            if (id == Guid.Empty) return Task.FromResult(AuthenticateResult.NoResult());
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, id.ToString()),
                new(ClaimTypes.Role, role), new("sid", token == "Bearer bad-session" ? "invalid" : Session.ToString()) };
            claims.AddRange(permissions.Select(p => new Claim("permission", p)));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name)));
        }
        protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
            ApiProblems.WriteAsync(Context, 401, "authentication_required", "Authentication required");
        protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
            ApiProblems.WriteAsync(Context, 403, "forbidden", "Forbidden");
    }

    private sealed class Ports : IPromotionCatalogRepository, ICouponCheckReader, IReferralReader,
        IIncentiveReader, IUnitOfWork, IIdempotentCommand
    {
        public List<VersionedPromotion> Rows { get; } = [];
        public int CommandCalls { get; private set; }
        public bool ReturnInvisibleCatalogRow { get; set; }
        public bool ReturnInconsistentCouponCounts { get; set; }
        public bool ReturnInvalidReferralUrl { get; set; }
        // The staff member of these tests holds the one city.
        public Task<IReadOnlyList<VersionedPromotion>> ListAsync(DateTimeOffset? visibleAt, Guid? after, int take, CancellationToken ct,
            Guid? rider = null, PromotionStaffScope? staff = null) =>
            Task.FromResult<IReadOnlyList<VersionedPromotion>>(Rows.Where(x => ReturnInvisibleCatalogRow || visibleAt is null ||
                (x.Enabled && x.ValidFrom <= visibleAt && x.ValidTo > visibleAt))
                .Where(x => after is null || x.Id.CompareTo(after.Value) > 0).OrderBy(x => x.Id).Take(take).ToArray());
        public Task<VersionedPromotion?> GetAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(Rows.SingleOrDefault(x => x.Id == id));
        public Task<bool> ReachesAsync(PromotionStaffScope staff, Guid promotionId, CancellationToken ct) =>
            Task.FromResult(Rows.Any(x => x.Id == promotionId && x.CityId == City));
        public Task<IReadOnlyList<Guid>> CitiesAsync(Guid actorId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>(actorId == Staff ? [City] : []);
        public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken ct) =>
            Task.FromResult(Rows.Any(x => x.Code == code && x.Id != exceptId));
        public void Add(VersionedPromotion promotion) => Rows.Add(promotion);
        public Task<CouponCheckSnapshot?> ReadAsync(Guid riderId, string code, Guid? quoteId, CancellationToken ct)
        {
            var p = Rows.SingleOrDefault(x => x.Code == code);
            return Task.FromResult(p is null ? null : new CouponCheckSnapshot(p.Terms,
                new CouponAccountFacts(riderId, 0, 0, ReturnInconsistentCouponCounts ? 1 : 0),
                quoteId == Quote && riderId == Rider ? new CouponQuoteFacts(Quote, Rider, Now.AddMinutes(1), 1000, "YER", false, Zone) : null, false,
                quoteId == Quote && riderId == Rider ? City : null));
        }
        public Task<ReferralProfile?> ReadAsync(Guid riderId, CancellationToken ct) =>
            Task.FromResult(riderId == Rider ? new ReferralProfile(Rider, "REF", ReturnInvalidReferralUrl ? "http://example.invalid/r" : "https://example.invalid/r") : null);
        public Task<IReadOnlyList<IncentiveSnapshot>> ListAsync(Guid captainId, Guid? after, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<IncentiveSnapshot>>(captainId == Captain ?
                [new(Captain, new IncentiveCampaign(Campaign, "Campaign", Now.AddDays(-1), Now.AddDays(1), 2, 1000),
                    [new(Guid.NewGuid(), Captain, Now)], null)] : []);
        public Task<IWorkTransaction> BeginAsync(string lockKey, CancellationToken ct) =>
            Task.FromResult<IWorkTransaction>(new Transaction());
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
        private sealed class Transaction : IWorkTransaction
        {
            public Task CommitAsync(CancellationToken ct) => Task.CompletedTask;
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
        public async Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload,
            string resourceLock, Func<Task<T>> execute, CancellationToken ct)
        {
            CommandCalls++;
            Assert.Equal(Staff, actor);
            Assert.Equal("createPromotion", operation);
            Assert.Equal(PromotionCatalogService.CatalogLock, resourceLock);
            return await execute();
        }
    }
    private sealed class Host : IAsyncDisposable
    {
        private readonly WebApplication app;
        public Ports Data { get; }
        public HttpClient Client { get; }
        private Host(WebApplication app, Ports data) { this.app = app; Data = data; Client = app.GetTestClient(); }
        public static async Task<Host> StartAsync(string[]? operations = null)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            var ports = new Ports();
            builder.Services.AddSingleton<IPromotionCatalogRepository>(ports);
            builder.Services.AddSingleton<ICouponCheckReader>(ports);
            builder.Services.AddSingleton<IReferralReader>(ports);
            builder.Services.AddSingleton<IIncentiveReader>(ports);
            builder.Services.AddSingleton<IUnitOfWork>(ports);
            builder.Services.AddSingleton<IIdempotentCommand>(ports);
            builder.Services.AddSingleton<TimeProvider>(new Clock());
            builder.Services.AddSingleton(new PromotionQuotaPolicy(10, 1));
            builder.Services.AddSingleton(new CouponCheckService(ports, new Clock(), DiscountRounding.Down));
            builder.Services.AddScoped<PromotionCatalogService>();
            builder.Services.AddScoped<ReferralReadService>();
            builder.Services.AddScoped<IncentiveReadService>();
            builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuth>("test", _ => { });
            builder.Services.AddAuthorization();
            builder.Services.AddExceptionHandler<ApiExceptionHandler>();
            builder.Services.AddProblemDetails();
            var app = builder.Build();
            app.UseExceptionHandler();
            app.UseAuthentication();
            app.UseAuthorization();
            if (operations is null)
            {
                app.MapPromotionCatalog(); app.MapCouponChecks(); app.MapReferralReads(); app.MapIncentiveReads();
            }
            else app.MapPromotionOperations(operations);
            await app.StartAsync();
            return new Host(app, ports);
        }
        public void Login(string? token) => Client.DefaultRequestHeaders.Authorization =
            token is null ? null : new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        public async Task<HttpResponseMessage> Write(HttpMethod method, string path, PromotionInput body,
            string? key = null, string? version = null)
        {
            using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
            if (key is not null) request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
            if (version is not null) request.Headers.TryAddWithoutValidation("If-Match", version);
            return await Client.SendAsync(request);
        }
        public async ValueTask DisposeAsync() { Client.Dispose(); await app.DisposeAsync(); }
    }

    [Fact]
    public async Task SelectedCatalogReadDoesNotExposeAnyUnselectedWriteOrOtherRead()
    {
        await using var host = await Host.StartAsync(["listPromotions"]);
        host.Login("staff-write");
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/v1/promotions")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed,
            (await host.Write(HttpMethod.Post, "/api/v1/promotions", Input, "valid-test-key-0001")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await host.Write(HttpMethod.Put, $"/api/v1/promotions/{Guid.NewGuid()}", Input, version: "\"1\"")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/v1/referral")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/v1/incentives")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await host.Client.PostAsJsonAsync("/api/v1/coupons/check", new CouponCheck("CODE", Quote))).StatusCode);
        Assert.Equal(0, host.Data.CommandCalls);
        Assert.Empty(host.Data.Rows);
    }

    [Fact]
    public async Task InvalidSelectionNeverPartiallyMapsRoutesAndDuplicateMappingIsRejected()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Services.AddScoped<PromotionCatalogService>();
        await using var app = builder.Build();
        var routes = (IEndpointRouteBuilder)app;
        app.MapPromotionOperations();
        Assert.Empty(routes.DataSources);
        Assert.Throws<ArgumentException>(() => app.MapPromotionOperations("listPromotions", "unknown"));
        Assert.Throws<ArgumentException>(() => app.MapPromotionOperations("listPromotions", "listPromotions"));
        Assert.Throws<InvalidOperationException>(() => app.MapPromotionOperations("listPromotions", "checkCoupon"));
        Assert.Empty(routes.DataSources);
        app.MapPromotionOperations("listPromotions");
        Assert.Single(routes.DataSources.SelectMany(x => x.Endpoints));
        Assert.Throws<InvalidOperationException>(() => app.MapPromotionOperations("createPromotion", "listPromotions"));
        Assert.Single(routes.DataSources.SelectMany(x => x.Endpoints));
    }

    [Fact]
    public async Task CatalogHttpPermissionsHeadersAndVersionMatchContract()
    {
        await using var host = await Host.StartAsync();
        const string path = "/api/v1/promotions";
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync(path)).StatusCode);
        host.Login("bad-session");
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.GetAsync(path)).StatusCode);
        host.Login("rider");
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Write(HttpMethod.Post, path, Input, "valid-test-key-0001")).StatusCode);
        host.Login("staff-read");
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Write(HttpMethod.Post, path, Input, "valid-test-key-0001")).StatusCode);
        host.Login("staff-write");
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Write(HttpMethod.Post, path, Input)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Write(HttpMethod.Post, path, Input, "short")).StatusCode);
        Assert.Equal(0, host.Data.CommandCalls);
        var response = await host.Write(HttpMethod.Post, path, Input, "valid-test-key-0001");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("\"1\"", response.Headers.ETag?.Tag);
        var created = (await response.Content.ReadFromJsonAsync<Promotion>())!;
        var resource = path + "/" + created.Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Write(HttpMethod.Put, resource, Input)).StatusCode);
        var update = await host.Write(HttpMethod.Put, resource, Input with { Enabled = false }, version: "\"1\"");
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal("\"2\"", update.Headers.ETag?.Tag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await host.Write(HttpMethod.Put, resource, Input, version: "\"1\"")).StatusCode);
        host.Login("rider");
        Assert.Empty((await host.Client.GetFromJsonAsync<PromotionPage>(path))!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.GetAsync(path + "?limit=101")).StatusCode);
        host.Login("staff-read");
        Assert.Single((await host.Client.GetFromJsonAsync<PromotionPage>(path))!.Items);
    }

    [Fact]
    public async Task CouponHttpRejectsClientPriceAndForeignQuoteAndWrongRole()
    {
        await using var host = await Host.StartAsync();
        host.Data.Rows.Add(new VersionedPromotion(new PromotionTerms(Guid.NewGuid(), "CODE", "Offer",
            Now.AddDays(-1), Now.AddDays(1), true, DiscountKind.Percentage, PromotionEligibility.All, 5000, null, null, null, null, City)));
        const string path = "/api/v1/coupons/check";
        host.Login("captain");
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.PostAsJsonAsync(path, new CouponCheck("CODE", Quote))).StatusCode);
        host.Login("rider");
        var preview = await host.Client.PostAsJsonAsync(path, new CouponCheck("CODE", Quote));
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Equal(500, (await preview.Content.ReadFromJsonAsync<CouponResult>())!.Discount!.MinorUnits);
        var missing = await host.Client.PostAsJsonAsync(path, new CouponCheck("CODE", Guid.NewGuid()));
        Assert.Equal("quote_not_found", (await missing.Content.ReadFromJsonAsync<CouponResult>())!.ReasonCode);
        using var injected = new StringContent("{\"code\":\"CODE\",\"fareMinor\":1}", Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.PostAsync(path, injected)).StatusCode);
    }

    [Fact]
    public async Task InvalidAuthoritativeReadFactsReturnTyped503InsteadOfFalseSuccess()
    {
        await using var host = await Host.StartAsync();
        host.Login("rider");
        host.Data.Rows.Add(new VersionedPromotion(new PromotionTerms(Guid.NewGuid(), "CODE", "Offer",
            Now.AddDays(-1), Now.AddDays(1), true, DiscountKind.Percentage, PromotionEligibility.All,
            5000, null, null, null, null, City)));
        host.Data.Rows.Add(new VersionedPromotion(new PromotionTerms(Guid.NewGuid(), "HIDDEN", "Hidden",
            Now.AddDays(-1), Now.AddDays(1), false, DiscountKind.Percentage, PromotionEligibility.All,
            5000, null, null, null, null, City)));

        async Task AssertUnavailable(HttpResponseMessage response)
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
                Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
                var problem = await response.Content.ReadFromJsonAsync<Problem>();
                Assert.NotNull(problem);
                Assert.Equal(503, problem.Status);
                Assert.Equal("storage_unavailable", problem.Code);
                Assert.False(string.IsNullOrWhiteSpace(problem.TraceId));
            }
        }

        host.Data.ReturnInvisibleCatalogRow = true;
        await AssertUnavailable(await host.Client.GetAsync("/api/v1/promotions"));
        host.Data.ReturnInvisibleCatalogRow = false;
        Assert.Single((await host.Client.GetFromJsonAsync<PromotionPage>("/api/v1/promotions"))!.Items);

        host.Data.ReturnInconsistentCouponCounts = true;
        await AssertUnavailable(await host.Client.PostAsJsonAsync("/api/v1/coupons/check", new CouponCheck("CODE", Quote)));
        host.Data.ReturnInconsistentCouponCounts = false;
        using var coupon = await host.Client.PostAsJsonAsync("/api/v1/coupons/check", new CouponCheck("CODE", Quote));
        coupon.EnsureSuccessStatusCode();
        Assert.Equal(500, (await coupon.Content.ReadFromJsonAsync<CouponResult>())!.Discount!.MinorUnits);

        host.Data.ReturnInvalidReferralUrl = true;
        await AssertUnavailable(await host.Client.GetAsync("/api/v1/referral"));
        host.Data.ReturnInvalidReferralUrl = false;
        Assert.Equal("REF", (await host.Client.GetFromJsonAsync<Referral>("/api/v1/referral"))!.Code);
        Assert.Equal(0, host.Data.CommandCalls);
    }

    [Fact]
    public async Task ReferralAndIncentiveHttpAreRoleScoped()
    {
        await using var host = await Host.StartAsync();
        host.Login("rider");
        var referral = await host.Client.GetFromJsonAsync<Referral>("/api/v1/referral");
        Assert.Equal("REF", referral!.Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.GetAsync("/api/v1/incentives")).StatusCode);
        host.Login("captain");
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.GetAsync("/api/v1/referral")).StatusCode);
        var campaign = Assert.Single((await host.Client.GetFromJsonAsync<IncentivePage>("/api/v1/incentives"))!.Items);
        Assert.Equal(Campaign, campaign.Id);
        Assert.Equal(1, campaign.Progress);
        Assert.Equal(2, campaign.Target);
        Assert.Equal(1000, campaign.Reward.MinorUnits);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.GetAsync("/api/v1/incentives?cursor=bad")).StatusCode);
    }
    private static readonly string IsolatedSchema = "promo_http_test_" + Guid.NewGuid().ToString("N");

    // Same sealed NuqlaDbContext and real foundation transaction/idempotency implementations,
    // but test-only model customizer relocates every table into a disposable schema.
    // No shared migration or production model change.
    public sealed class IsolatedModelCustomizer(ModelCustomizerDependencies dependencies)
        : RelationalModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);
            if (modelBuilder.Model.FindEntityType(typeof(VersionedPromotion)) is null)
                PromotionConfiguration.Configure(modelBuilder, IsolatedSchema);
            foreach (var entity in modelBuilder.Model.GetEntityTypes())
                if (entity.GetTableName() is not null) entity.SetSchema(IsolatedSchema);
        }
    }

    [Fact]
    public void IsolatedHttpDatabaseModelDoesNotUseProductionSchemas()
    {
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, "Host=localhost;Database=nuqla_test;Username=nuqla_test");
        options.ReplaceService<IModelCustomizer, IsolatedModelCustomizer>();
        using var db = new NuqlaDbContext(options.Options);
        Assert.All(db.Model.GetEntityTypes().Where(x => x.GetTableName() is not null),
            x => Assert.Equal(IsolatedSchema, x.GetSchema()));
        var sql = db.Database.GenerateCreateScript();
        Assert.Contains("idempotency_records", sql);
        Assert.Contains("ck_idempotency_hash", sql);
        Assert.Contains("ck_promotion_discount", sql);
    }

    [PostgresFact]
    public async Task RealHttpCatalogAndIdempotencyCommitTogetherAndRejectReplayMismatch()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Services.AddDbContext<NuqlaDbContext>(options =>
        {
            NuqlaDbContext.Configure(options, cs.ConnectionString);
            options.ReplaceService<IModelCustomizer, IsolatedModelCustomizer>();
        });
        builder.Services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        builder.Services.AddScoped<IIdempotentCommand, IdempotentCommand>();
        builder.Services.AddSingleton<TimeProvider>(new Clock());
        builder.Services.AddPromotionCatalog(new PromotionQuotaPolicy(10, 1));
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuth>("test", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddExceptionHandler<ApiExceptionHandler>();
        builder.Services.AddProblemDetails();
        await using var app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapPromotionCatalog();

        // Use native Npgsql for generated DDL; EF ExecuteSqlRaw interprets regex braces as format placeholders.
        await using var connection = new NpgsqlConnection(cs.ConnectionString);
        await connection.OpenAsync();
        try
        {
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                await using var ddl = new NpgsqlCommand(db.Database.GenerateCreateScript(), connection);
                await ddl.ExecuteNonQueryAsync();
                // The staff member of this host works in the offer's city.
                await Coverage.PromotionCityData.AssignAsync(db, Staff, City);
            }
            await app.StartAsync();
            using var client = app.GetTestClient();
            client.DefaultRequestHeaders.Authorization = new("Bearer", "staff-write");
            const string path = "/api/v1/promotions";
            const string key = "postgres-replay-key-0001";

            async Task<HttpResponseMessage> Send(HttpMethod method, string uri, PromotionInput payload,
                string? idempotency = null, string? version = null)
            {
                using var request = new HttpRequestMessage(method, uri) { Content = JsonContent.Create(payload) };
                if (idempotency is not null) request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotency);
                if (version is not null) request.Headers.TryAddWithoutValidation("If-Match", version);
                return await client.SendAsync(request);
            }

            var responses = await Task.WhenAll(Send(HttpMethod.Post, path, Input, key),
                Send(HttpMethod.Post, path, Input, key));
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
            var a = (await responses[0].Content.ReadFromJsonAsync<Promotion>())!;
            var b = (await responses[1].Content.ReadFromJsonAsync<Promotion>())!;
            Assert.Equal(a, b);
            Assert.Equal("\"1\"", responses[0].Headers.ETag?.Tag);
            using var mismatch = await Send(HttpMethod.Post, path, Input with { Title = "changed" }, key);
            Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
            using var duplicate = await Send(HttpMethod.Post, path, Input, "different-replay-key-001");
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            var resource = path + "/" + a.Id;
            using var update = await Send(HttpMethod.Put, resource, Input with { Enabled = false }, version: "\"1\"");
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
            Assert.Equal("\"2\"", update.Headers.ETag?.Tag);
            using var stale = await Send(HttpMethod.Put, resource, Input, version: "\"1\"");
            Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

            await using var fresh = app.Services.CreateAsyncScope();
            var verify = fresh.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            var row = Assert.Single(await verify.Set<VersionedPromotion>().AsNoTracking().ToListAsync());
            Assert.False(row.Enabled);
            Assert.Equal(2, row.Version);
            Assert.Equal(10, row.Terms.TotalQuota);
            Assert.Equal(1, row.Terms.PerActorQuota);
            Assert.Single(await verify.IdempotencyRecords.AsNoTracking().ToListAsync());
        }
        finally
        {
            using var identifiers = new NpgsqlCommandBuilder();
            await using var cleanup = new NpgsqlCommand("DROP SCHEMA IF EXISTS " +
                identifiers.QuoteIdentifier(IsolatedSchema) + " CASCADE", connection);
            await cleanup.ExecuteNonQueryAsync();
        }
    }
    // Only TRP authority is controlled. Session authentication, persisted pricing facts, scoped DI,
    // promotion repositories, coupon counts and incentive assignments use real PostgreSQL.
    private sealed class ReadAuthorities(Guid captainId)
        : IRiderCouponTripFactsSource, IIncentiveTripSource
    {
        public Task<RiderCouponTripFacts> ReadAsync(Guid rider, CancellationToken ct) =>
            Task.FromResult(new RiderCouponTripFacts(rider, 0, false));

        public Task<IReadOnlyList<CompletedTripFact>> ReadCompletedAsync(Guid captain,
            DateTimeOffset startsAt, DateTimeOffset expiresAt, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CompletedTripFact>>(captain == captainId
                ? [new(Guid.NewGuid(), captain, Now)] : []);
    }

    [PostgresFact]
    public async Task RealSessionsAndScopedRepositoriesQualifyCouponAndIncentiveReads()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        var riderId = Guid.NewGuid();
        var captainId = Guid.NewGuid();
        Guid quoteId, unverifiedId, consumedId, expiredId;
        var campaignId = Guid.NewGuid();
        var otherCampaignId = Guid.NewGuid();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration["ConnectionStrings:Nuqla"] = cs.ConnectionString;
        builder.AddNuqla();
        builder.Services.AddDbContext<NuqlaDbContext>(options =>
            options.ReplaceService<IModelCustomizer, IsolatedModelCustomizer>());
        builder.Services.AddSingleton<TimeProvider>(new Clock());
        var authority = new ReadAuthorities(captainId);
        builder.Services.AddScoped<IRiderCouponTripFactsSource>(_ => authority);
        builder.Services.AddScoped<IIncentiveTripSource>(_ => authority);
        builder.Services.AddPricingCouponIntegration(DiscountRounding.Down);
        builder.Services.AddIncentiveProgress();
        await using var app = builder.Build();
        app.UseExceptionHandler();
        app.UseRouting();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.MapCouponChecks();
        app.MapIncentiveReads();

        await using var connection = new NpgsqlConnection(cs.ConnectionString);
        await connection.OpenAsync();
        try
        {
            Session rider, otherRider, captain, otherCaptain;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var sp = scope.ServiceProvider;
                var db = sp.GetRequiredService<NuqlaDbContext>();
                Assert.IsType<CouponQuoteFactsAdapter>(sp.GetRequiredService<ICouponQuoteFactsSource>());
                Assert.IsType<PromotionBookingCouponGuard>(sp.GetRequiredService<IPricingBookingCouponGuard>());
                Assert.NotNull(sp.GetRequiredService<CoordinatedCouponFareParticipant>());
                Assert.Same(sp.GetRequiredService<ICouponCheckReader>(), sp.GetRequiredService<ICouponBookingRepository>());
                Assert.Null(sp.GetService<IIncentiveLedger>());
                Assert.Null(sp.GetService<IncentiveSettlementParticipant>());
                await using var ddl = new NpgsqlCommand(db.Database.GenerateCreateScript(), connection);
                await ddl.ExecuteNonQueryAsync();
                Session Seed(Guid id, string role)
                {
                    var account = new UserAccount(id, IdentityTestHost.Phone(), role, Now);
                    db.Add(account);
                    return sp.GetRequiredService<SessionService>().Create(account);
                }
                rider = Seed(riderId, "rider");
                otherRider = Seed(Guid.NewGuid(), "rider");
                captain = Seed(captainId, "captain");
                otherCaptain = Seed(Guid.NewGuid(), "captain");
                var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
                    1001, 0, 0, 0, 0, 10000, 1250, Now.AddMinutes(-10), true);
                StoredFareQuote Quote(bool verified, DateTimeOffset? issuedAt = null)
                {
                    var issued = issuedAt ?? Now;
                    var q = FareCalculator.Issue(riderId, Guid.NewGuid(), Guid.NewGuid(),
                        tariff.ZoneId, tariff.CategoryId, 1, 1000, 60, false, tariff, issued, TimeSpan.FromMinutes(5));
                    if (verified) q.BindRouteEvidence(new FareRouteEvidence(tariff.ZoneId, 1, 10000,
                        tariff.ZoneId, 1, 10000, 1, 15.3, 44.2, 15.4, 44.3, issued));
                    return q;
                }
                var price = Quote(true);
                var unverified = Quote(false);
                var consumed = Quote(true);
                var expired = Quote(true, Now.AddMinutes(-5));
                expiredId = expired.Id;
                Assert.Equal(Now, expired.ExpiresAt);
                consumed.MarkConsumed(Guid.NewGuid(), Now);
                quoteId = price.Id;
                unverifiedId = unverified.Id;
                consumedId = consumed.Id;
                Assert.Equal(1001L, price.AmountMinorUnits);
                db.AddRange(tariff, price, unverified, consumed, expired);

                db.Add(new VersionedPromotion(new PromotionTerms(Guid.NewGuid(), "ACTUALREAD", "Offer",
                    Now.AddDays(-1), Now.AddDays(1), true, DiscountKind.Percentage,
                    PromotionEligibility.All, 5000, null, null, 10, 1, City)));
                // The quotes start in a zone of the offer's city.
                await Coverage.PromotionCityData.AddZoneAsync(db, tariff.ZoneId, City);
                db.AddRange(
                    new IncentiveCampaign(campaignId, "Assigned", Now.AddDays(-1), Now.AddDays(1), 2, 1000),
                    new IncentiveCampaign(otherCampaignId, "Other", Now.AddDays(-1), Now.AddDays(1), 2, 2000),
                    new IncentiveAssignment(campaignId, captainId, null),
                    new IncentiveAssignment(otherCampaignId, otherCaptain.ActorId, null));
                await db.SaveChangesAsync();
            }

            await app.StartAsync();
            using var client = app.GetTestClient();
            async Task<HttpResponseMessage> Send(HttpMethod method, string path, Session? session, object? body = null)
            {
                using var request = new HttpRequestMessage(method, path);
                if (session is not null) request.Headers.Authorization = new("Bearer", session.AccessToken);
                if (body is not null) request.Content = JsonContent.Create(body);
                return await client.SendAsync(request);
            }
            const string couponPath = "/api/v1/coupons/check";
            const string incentivePath = "/api/v1/incentives";
            var input = new CouponCheck("ACTUALREAD", quoteId);
            using var anonymous = await Send(HttpMethod.Post, couponPath, null, input);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            using var own = await Send(HttpMethod.Post, couponPath, rider, input);
            own.EnsureSuccessStatusCode();
            var result = (await own.Content.ReadFromJsonAsync<CouponResult>())!;
            Assert.True(result.Eligible);
            Assert.Equal(500, result.Discount!.MinorUnits);
            using var foreign = await Send(HttpMethod.Post, couponPath, otherRider, input);
            foreign.EnsureSuccessStatusCode();
            var denied = (await foreign.Content.ReadFromJsonAsync<CouponResult>())!;
            Assert.False(denied.Eligible);
            Assert.Equal("quote_not_found", denied.ReasonCode);
            foreach (var unavailableId in new[] { Guid.NewGuid(), unverifiedId, consumedId, expiredId })
            {
                using var unavailable = await Send(HttpMethod.Post, couponPath, rider,
                    input with { QuoteId = unavailableId });
                unavailable.EnsureSuccessStatusCode();
                Assert.Equal(denied, await unavailable.Content.ReadFromJsonAsync<CouponResult>());
            }

            using var wrongRole = await Send(HttpMethod.Post, couponPath, captain, input);
            Assert.Equal(HttpStatusCode.Forbidden, wrongRole.StatusCode);
            using var progress = await Send(HttpMethod.Get, incentivePath, captain);
            progress.EnsureSuccessStatusCode();
            var row = Assert.Single((await progress.Content.ReadFromJsonAsync<IncentivePage>())!.Items);
            Assert.Equal(campaignId, row.Id);
            Assert.Equal(1, row.Progress);
            Assert.Equal(1000, row.Reward.MinorUnits);
            using var other = await Send(HttpMethod.Get, incentivePath, otherCaptain);
            other.EnsureSuccessStatusCode();
            var otherRow = Assert.Single((await other.Content.ReadFromJsonAsync<IncentivePage>())!.Items);
            Assert.Equal(otherCampaignId, otherRow.Id);
            Assert.Equal(0, otherRow.Progress);
            // Resolve real participants from the same request scope and exercise the caller's
            // transaction. No HTTP read may create a binding; an explicit participant may stage
            // it, but rollback must discard it. No production booking route is activated.
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var sp = scope.ServiceProvider;
                var db = sp.GetRequiredService<NuqlaDbContext>();
                var actor = await sp.GetRequiredService<SessionService>().AuthenticateAsync(rider.AccessToken, default);
                Assert.NotNull(actor);
                await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync(PricingService.TariffLock, default);
                var price = await db.Set<StoredFareQuote>().SingleAsync(x => x.Id == quoteId);
                var guard = sp.GetRequiredService<IPricingBookingCouponGuard>();
                var bookingId = Guid.NewGuid();
                var missingBinding = await Assert.ThrowsAsync<AppFault>(() =>
                    guard.StageAsync(actor, price, bookingId, true, default));
                Assert.Equal(409, missingBinding.Status);
                Assert.Null(await guard.StageAsync(actor, price, bookingId, false, default));
                var binding = await sp.GetRequiredService<PersistedCouponBookingParticipant>().BindForIssueAsync(
                    actor, new TrustedCouponQuote(price.Id, price.RiderId, price.AmountMinorUnits,
                        price.Currency, price.ExpiresAt, price.ZoneId), input.Code, default);
                Assert.Equal(500, binding.DiscountMinor);
                await db.SaveChangesAsync();
                var error = await Assert.ThrowsAsync<AppFault>(() =>
                    guard.StageAsync(actor, price, bookingId, false, default));
                Assert.Equal(409, error.Status);
                var receipt = await guard.StageAsync(actor, price, bookingId, true, default);
                Assert.NotNull(receipt);
                Assert.Equal(quoteId, receipt.QuoteId);
                Assert.Equal(riderId, receipt.RiderId);
                Assert.Equal(bookingId, receipt.BookingId);
                Assert.Equal(1001L, receipt.GrossFareMinor);
                Assert.Equal(500L, receipt.DiscountMinor);
                await db.SaveChangesAsync();
                var redemption = await db.Set<CouponRedemption>().AsNoTracking()
                    .SingleAsync(x => x.QuoteId == quoteId);
                Assert.Equal(bookingId, redemption.BookingId);
                Assert.Equal(500L, redemption.DiscountMinor);
                // Caller owns the booking; disposal without commit rolls both writes back.
            }
            using var afterRollback = await Send(HttpMethod.Post, couponPath, rider, input);
            afterRollback.EnsureSuccessStatusCode();
            Assert.Equal(result, await afterRollback.Content.ReadFromJsonAsync<CouponResult>());
            // A new committed tariff revision invalidates the old preview even though its
            // time window remains open. Seed isolated pricing evidence under the tariff lock;
            // this is not a substitute for the production tariff approval workflow.
            Guid revisedQuoteId;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var sp = scope.ServiceProvider;
                var db = sp.GetRequiredService<NuqlaDbContext>();
                await using var tx = await sp.GetRequiredService<IUnitOfWork>()
                    .BeginAsync(PricingService.TariffLock, default);
                var oldPrice = await db.Set<StoredFareQuote>().AsNoTracking().SingleAsync(x => x.Id == quoteId);
                var revisedTariff = new FareTariff(oldPrice.TariffId, oldPrice.ZoneId, oldPrice.CategoryId,
                    oldPrice.TariffVersion + 1, 1003, 0, 0, 0, 0, 10000, 1250, Now, true);
                var revisedQuote = FareCalculator.Issue(riderId, oldPrice.PickupId, oldPrice.DestinationId,
                    revisedTariff.ZoneId, revisedTariff.CategoryId, 1, 1000, 60, false,
                    revisedTariff, Now, TimeSpan.FromMinutes(5));
                revisedQuote.BindRouteEvidence(oldPrice.RouteEvidence!);
                Assert.Equal(1003L, revisedQuote.AmountMinorUnits);
                revisedQuoteId = revisedQuote.Id;
                db.AddRange(revisedTariff, revisedQuote);
                await tx.CommitAsync(default);
            }
            using var stale = await Send(HttpMethod.Post, couponPath, rider, input);
            stale.EnsureSuccessStatusCode();
            Assert.Equal(denied, await stale.Content.ReadFromJsonAsync<CouponResult>());
            using var revised = await Send(HttpMethod.Post, couponPath, rider, input with { QuoteId = revisedQuoteId });
            revised.EnsureSuccessStatusCode();
            var revisedResult = (await revised.Content.ReadFromJsonAsync<CouponResult>())!;
            Assert.True(revisedResult.Eligible);
            Assert.Equal(501L, revisedResult.Discount!.MinorUnits);
            using var riderDenied = await Send(HttpMethod.Get, incentivePath, rider);
            Assert.Equal(HttpStatusCode.Forbidden, riderDenied.StatusCode);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<SessionService>().LogoutAsync(rider.AccessToken, default);
            }
            using var revoked = await Send(HttpMethod.Post, couponPath, rider, input);
            Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
            await using var fresh = app.Services.CreateAsyncScope();
            var verify = fresh.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            Assert.Empty(await verify.Set<QuotedCoupon>().ToListAsync());
            Assert.Empty(await verify.Set<CouponRedemption>().ToListAsync());
            Assert.Empty(await verify.Set<IncentiveSettlement>().ToListAsync());
        }
        finally
        {
            using var identifiers = new NpgsqlCommandBuilder();
            await using var cleanup = new NpgsqlCommand("DROP SCHEMA IF EXISTS " +
                identifiers.QuoteIdentifier(IsolatedSchema) + " CASCADE", connection);
            await cleanup.ExecuteNonQueryAsync();
        }
    }
}
