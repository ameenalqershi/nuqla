using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Identity;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Api.Composition;
using Nuqla.Api.Fleet;
using Nuqla.Api.Support;
using Nuqla.Application.Fleet;
using Nuqla.Application.Reporting;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Support;

namespace Nuqla.IntegrationTests;

/// <summary>
/// Qualification only: verify that the independently accepted catalog and inbox
/// backends can coexist without exposing their blocked operations. This does not
/// enable the candidate routes in Program or assert original-screen acceptance.
/// When activation is explicitly approved, qualify the actual default host.
/// </summary>
public sealed class SelectiveActivationTests
{
    private static readonly string[] CandidateIds =
        ["listCategories", "listNotifications", "readNotification"];

    [Fact]
    public async Task CandidateCompositionAddsExactlyThreeAuthorizedRoutesWithoutChangingDefaultHost()
    {
        using var resource = typeof(Health).Assembly.GetManifestResourceStream("Nuqla.OpenApi.V1")
            ?? throw new InvalidOperationException("Missing OpenAPI contract");
        using var contract = await JsonDocument.ParseAsync(resource);
        var declared = (from path in contract.RootElement.GetProperty("paths").EnumerateObject()
                        from method in path.Value.EnumerateObject()
                        select (Id: method.Value.GetProperty("operationId").GetString()!,
                            Route: method.Name.ToUpperInvariant() + " " + path.Name,
                            Implemented: method.Value.GetProperty("x-implementation-status").GetString() == "implemented"))
            .ToArray();
        var candidates = declared.Where(x => CandidateIds.Contains(x.Id, StringComparer.Ordinal)).ToArray();
        Assert.Equal(CandidateIds.Order().ToArray(), candidates.Select(x => x.Id).Order().ToArray());
        Assert.All(candidates, candidate => Assert.False(candidate.Implemented));

        // Inspect the actual current Program, rather than assuming a route count.
        await using var factory = new WebApplicationFactory<Program>();
        using var existingClient = factory.CreateClient();
        var existing = VersionedRoutes(factory.Services.GetRequiredService<EndpointDataSource>().Endpoints);
        Assert.Equal(declared.Where(x => x.Implemented).Select(x => x.Route).Order().ToArray(),
            existing.Order().ToArray());
        Assert.Empty(existing.Intersect(candidates.Select(x => x.Route), StringComparer.Ordinal));

        // Compose both proposed increments together; deliberately omit the
        // grouped Fleet and Support mappings, and do not register any workers.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration["ConnectionStrings:Nuqla"] = "";
        builder.AddNuqla();
        builder.Services.AddFleetCatalog();
        builder.Services.AddSupportRepository().AddSupportInbox();
        Assert.DoesNotContain(builder.Services, d => d.ServiceType == typeof(SupportTicketService)
            || d.ServiceType == typeof(NoticeBroadcastService)
            || d.ServiceType == typeof(AttachmentUploadService)
            || d.ServiceType == typeof(ISupportTripAuthority)
            || d.ServiceType == typeof(ISupportAssignmentAuthority)
            || d.ServiceType == typeof(ISupportPushProvider)
            || d.ServiceType == typeof(IPrivateAttachmentStorage)
            || d.ServiceType == typeof(INoticeAudienceAuthority)
            || d.ServiceType == typeof(ScopedFleetVehicleReader)
            || d.ServiceType == typeof(ScopedFleetCategoryCommand)
            || d.ServiceType == typeof(FleetVehicleReviewCommand)
            || d.ServiceType == typeof(ReportQueryService));
        await using var app = builder.Build();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseRouting();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.MapFleetCategoryCatalog();
        app.MapSupportOperations("listNotifications", "readNotification");

        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).ToArray();
        var added = VersionedRoutes(endpoints);
        Assert.Equal(candidates.Select(x => x.Route).Order().ToArray(), added.Order().ToArray());
        Assert.Equal(existing.Length + candidates.Length,
            existing.Concat(added).Distinct(StringComparer.Ordinal).Count());

        // Preserve the stronger GUID route constraint while matching the
        // OpenAPI path placeholder. Do not weaken it just for parity tests.
        Assert.Contains(endpoints.OfType<RouteEndpoint>(), e =>
            e.RoutePattern.RawText == "/api/v1/notifications/{id:guid}/read");

        await app.StartAsync();
        using var client = app.GetTestClient();
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/vehicle-categories")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/v1/notifications/{id}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/v1/notifications/not-a-guid/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/tickets")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/v1/notifications/preview", null)).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.PostAsync("/api/v1/notifications", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync("/api/v1/captains/me/vehicle", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync($"/api/v1/vehicle-categories/{id}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/v1/vehicles/{id}/decision", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/dashboard")).StatusCode);

        // The normal host remains unmodified. The candidate mappings above
        // are isolated to this test and no manifest changes are allowed here.
        Assert.Equal(HttpStatusCode.NotFound, (await existingClient.GetAsync("/api/v1/vehicle-categories")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await existingClient.GetAsync("/api/v1/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await existingClient.PostAsync($"/api/v1/notifications/{id}/read", null)).StatusCode);
    }

    [PostgresFact]
    public async Task CombinedCandidatesUseIndependentLivePermissionsAndRecipientOwnedPersistence()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var pg = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", pg.Database ?? "", StringComparison.Ordinal);
        pg.Database = "nuqla_selective_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, pg.ConnectionString);
        await using var setup = new NuqlaDbContext(options.Options);
        var created = false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await DatabaseMigrator.MigrateAsync(setup);
            Assert.Empty(await setup.Database.GetPendingMigrationsAsync());

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Nuqla"] = pg.ConnectionString;
            builder.AddNuqla();
            builder.Services.AddFleetCatalog();
            builder.Services.AddSupportRepository().AddSupportInbox();
            await using var app = builder.Build();
            app.UseExceptionHandler();
            app.UseStatusCodePages();
            app.UseRouting();
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();
            app.MapFleetCategoryCatalog();
            app.MapSupportOperations("listNotifications", "readNotification");
            await app.StartAsync();

            using var staff = app.GetTestClient();
            using var rider = app.GetTestClient();
            var staffSession = await Seed(app, staff, "control", "cap-02.listCategories");
            var riderSession = await Seed(app, rider, "rider");
            var enabled = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
            var disabled = new FleetCategory(Guid.NewGuid(), "Unavailable", 6, false, null);
            var now = DateTimeOffset.UtcNow.AddMinutes(-1);
            var own = new RecipientNotice(staffSession.ActorId, "Staff notice", "Staff only", "support", now);
            var foreign = new RecipientNotice(riderSession.ActorId, "Rider notice", "Rider only", "support", now);
            setup.AddRange(enabled, disabled, own, foreign);
            await setup.SaveChangesAsync();

            const string categories = "/api/v1/vehicle-categories";
            const string notices = "/api/v1/notifications";
            string ReadPath(Guid id) => notices + "/" + id + "/read";
            var wire = WireValidator.FromEmbeddedContract();
            async Task<T> Read<T>(HttpResponseMessage response)
            {
                using (response)
                {
                    response.EnsureSuccessStatusCode();
                    return wire.Decode<T>(await response.Content.ReadAsStringAsync());
                }
            }

            Assert.Equal(2, (await Read<VehicleCategoryPage>(await staff.GetAsync(categories))).Items.Count);
            Assert.Equal(enabled.Id, Assert.Single((await Read<VehicleCategoryPage>(await rider.GetAsync(categories))).Items).Id);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(notices)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync(ReadPath(own.Id), null)).StatusCode);
            Assert.Equal(foreign.Id, Assert.Single((await Read<NoticePage>(await rider.GetAsync(notices))).Items).Id);

            // The same still-valid token must see current persisted permissions,
            // never inherit catalog grants as inbox grants or vice versa.
            async Task ChangeGrants(params string[] permissions)
            {
                await using var db = new NuqlaDbContext(options.Options);
                var account = await db.Set<UserAccount>().SingleAsync(a => a.Id == staffSession.ActorId);
                account.SetPermissions(permissions);
                await db.SaveChangesAsync();
            }

            await ChangeGrants("eng-02.listNotifications");
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(categories)).StatusCode);
            Assert.Equal(own.Id, Assert.Single((await Read<NoticePage>(await staff.GetAsync(notices))).Items).Id);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync(ReadPath(own.Id), null)).StatusCode);

            await ChangeGrants("cap-02.listCategories", "eng-02.readNotification");
            Assert.Equal(2, (await Read<VehicleCategoryPage>(await staff.GetAsync(categories))).Items.Count);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(notices)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await staff.PostAsync(ReadPath(foreign.Id), null)).StatusCode);
            var reads = await Task.WhenAll(staff.PostAsync(ReadPath(own.Id), null), staff.PostAsync(ReadPath(own.Id), null));
            Assert.All(reads, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));

            await ChangeGrants();
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(categories)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(notices)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync(ReadPath(own.Id), null)).StatusCode);
            await using (var scope = app.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<SessionService>().LogoutAsync(riderSession.AccessToken, default);
            Assert.Equal(HttpStatusCode.Unauthorized, (await rider.GetAsync(categories)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await rider.GetAsync(notices)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await rider.PostAsync(ReadPath(foreign.Id), null)).StatusCode);

            await using var verify = new NuqlaDbContext(options.Options);
            var persisted = await verify.Set<RecipientNotice>().AsNoTracking().ToListAsync();
            Assert.NotNull(persisted.Single(n => n.Id == own.Id).ReadAt);
            Assert.Null(persisted.Single(n => n.Id == foreign.Id).ReadAt);
            Assert.Equal(2, await verify.Set<FleetCategory>().CountAsync());
            Assert.True((await verify.Set<FleetCategory>().SingleAsync(c => c.Id == enabled.Id)).Enabled);
            Assert.False((await verify.Set<FleetCategory>().SingleAsync(c => c.Id == disabled.Id)).Enabled);
            Assert.Empty(await verify.Set<RegisteredVehicle>().ToListAsync());
            Assert.Empty(await verify.OutboxMessages.ToListAsync());
        }
        finally
        {
            if (created) await setup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<Session> Seed(WebApplication app, HttpClient client, string role, params string[] permissions)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var account = new UserAccount(Guid.NewGuid(), role == "control"
            ? "admin:" + Guid.NewGuid().ToString("N")[..12] : IdentityTestHost.Phone(), role, DateTimeOffset.UtcNow);
        if (role == "control") account.SetPermissions(permissions);
        db.Add(account);
        var session = scope.ServiceProvider.GetRequiredService<SessionService>().Create(account);
        await db.SaveChangesAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return session;
    }

    private static string[] VersionedRoutes(IEnumerable<Microsoft.AspNetCore.Http.Endpoint> endpoints) =>
        endpoints.OfType<RouteEndpoint>()
            .Where(e => (e.RoutePattern.RawText ?? "").StartsWith("/api/v1/", StringComparison.Ordinal))
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                .Select(method => method.ToUpperInvariant() + " " +
                    e.RoutePattern.RawText!.Replace("{id:guid}", "{id}", StringComparison.Ordinal)))
            .ToArray();
}
