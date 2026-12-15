using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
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
using Nuqla.Application.Fleet;
using Nuqla.Application.Reporting;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Support;

namespace Nuqla.IntegrationTests;

/// <summary>
/// Qualification branch only: verify actual default Program registration for
/// the selected catalog and inbox operations. Original-screen acceptance and
/// supervisor release approval remain separate gates.
/// </summary>
public sealed class SelectiveActivationTests
{
    private static readonly string[] CandidateIds =
        ["listCategories", "listNotifications", "readNotification"];

    [Fact]
    public async Task DefaultHostExposesExactlyTheSelectedAuthorizedRoutes()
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
        Assert.All(candidates, candidate => Assert.True(candidate.Implemented));
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:Nuqla"] = "" })));
        using var client = factory.CreateClient();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints;
        var actual = VersionedRoutes(endpoints);
        Assert.Equal(declared.Where(x => x.Implemented).Select(x => x.Route).Order().ToArray(),
            actual.Order().ToArray());
        Assert.Equal(20, actual.Length);
        Assert.Equal(actual.Length, actual.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(endpoints.OfType<RouteEndpoint>(), e =>
            e.RoutePattern.RawText == "/api/v1/notifications/{id:guid}/read");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var sp = scope.ServiceProvider;
            Assert.NotNull(sp.GetService<FleetCatalogService>());
            Assert.NotNull(sp.GetService<NoticeInboxService>());
            Assert.Null(sp.GetService<SupportTicketService>());
            Assert.Null(sp.GetService<NoticeBroadcastService>());
            Assert.Null(sp.GetService<AttachmentUploadService>());
            Assert.Null(sp.GetService<ISupportTripAuthority>());
            Assert.Null(sp.GetService<ISupportAssignmentAuthority>());
            Assert.Null(sp.GetService<ISupportPushProvider>());
            Assert.Null(sp.GetService<IPrivateAttachmentStorage>());
            Assert.Null(sp.GetService<INoticeAudienceAuthority>());
            Assert.Null(sp.GetService<ScopedFleetVehicleReader>());
            Assert.Null(sp.GetService<ScopedFleetCategoryCommand>());
            Assert.Null(sp.GetService<FleetVehicleReviewCommand>());
            Assert.Null(sp.GetService<ReportQueryService>());
        }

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

            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
                b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["ConnectionStrings:Nuqla"] = pg.ConnectionString })));
            using var staff = factory.CreateClient();
            using var rider = factory.CreateClient();
            using var captain = factory.CreateClient();
            var staffSession = await Seed(factory.Services, staff, "control", "cap-02.listCategories");
            var riderSession = await Seed(factory.Services, rider, "rider");
            var captainSession = await Seed(factory.Services, captain, "captain");
            var enabled = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
            var disabled = new FleetCategory(Guid.NewGuid(), "Unavailable", 6, false, null);
            var now = DateTimeOffset.UtcNow.AddMinutes(-1);
            var own = new RecipientNotice(staffSession.ActorId, "Staff notice", "Staff only", "support", now);
            var foreign = new RecipientNotice(riderSession.ActorId, "Rider notice", "Rider only", "support", now);
            var captainNotice = new RecipientNotice(captainSession.ActorId, "Captain notice", "Captain only", "support", now);
            var riderRead = new RecipientNotice(riderSession.ActorId, "Rider own read", "Rider only", "support", now);
            setup.AddRange(enabled, disabled, own, foreign, captainNotice, riderRead);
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
            Assert.Equal(new[] { foreign.Id, riderRead.Id }.Order(),
                (await Read<NoticePage>(await rider.GetAsync(notices))).Items.Select(n => n.Id).Order());
            Assert.Equal(enabled.Id, Assert.Single((await Read<VehicleCategoryPage>(await captain.GetAsync(categories))).Items).Id);
            using (var response = await captain.GetAsync(notices))
            {
                Assert.True(response.Headers.CacheControl?.NoStore == true);
                Assert.Equal(captainNotice.Id, Assert.Single((await Read<NoticePage>(response)).Items).Id);
            }
            Assert.Equal(HttpStatusCode.NotFound, (await captain.PostAsync(ReadPath(foreign.Id), null)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await rider.PostAsync(ReadPath(captainNotice.Id), null)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await captain.PostAsync(ReadPath(captainNotice.Id), null)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await rider.PostAsync(ReadPath(riderRead.Id), null)).StatusCode);
            Assert.NotNull(Assert.Single((await Read<NoticePage>(await captain.GetAsync(notices))).Items).ReadAt);
            Assert.NotNull((await Read<NoticePage>(await rider.GetAsync(notices))).Items.Single(n => n.Id == riderRead.Id).ReadAt);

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
            await using (var scope = factory.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<SessionService>().LogoutAsync(riderSession.AccessToken, default);
            Assert.Equal(HttpStatusCode.Unauthorized, (await rider.GetAsync(categories)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await rider.GetAsync(notices)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await rider.PostAsync(ReadPath(foreign.Id), null)).StatusCode);

            await using var verify = new NuqlaDbContext(options.Options);
            var persisted = await verify.Set<RecipientNotice>().AsNoTracking().ToListAsync();
            Assert.NotNull(persisted.Single(n => n.Id == own.Id).ReadAt);
            Assert.Null(persisted.Single(n => n.Id == foreign.Id).ReadAt);
            Assert.NotNull(persisted.Single(n => n.Id == captainNotice.Id).ReadAt);
            Assert.NotNull(persisted.Single(n => n.Id == riderRead.Id).ReadAt);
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

    private static async Task<Session> Seed(IServiceProvider services, HttpClient client, string role, params string[] permissions)
    {
        await using var scope = services.CreateAsyncScope();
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
