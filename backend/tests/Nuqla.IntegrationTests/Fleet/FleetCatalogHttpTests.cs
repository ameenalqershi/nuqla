using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Composition;
using Nuqla.Api.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Application.Fleet;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Geography;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Persistence.Configurations;
using Npgsql;

namespace Nuqla.IntegrationTests.Fleet;

public sealed class FleetCatalogHttpTests
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();

    [Fact]
    public void ProductionFleetMappingMatchesMigrationSnapshot()
    {
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, "Host=localhost;Database=nuqla_test;Username=nuqla_test");
        using var db = new NuqlaDbContext(options.Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var script = db.Database.GenerateCreateScript();
        Assert.Contains("fleet.vehicle_categories", script);
        Assert.Contains("fleet.vehicles", script);
        Assert.Contains("fleet.captain_duty", script);
        Assert.Contains("ck_duty_trip", script);
        Assert.Contains("geography.captain_locations", script);
    }

    [Fact]
    public async Task CategoryCatalogMappingDoesNotExposeVehicleMutation()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Services.AddFleetCatalog();
        await using var app = builder.Build();
        app.MapFleetCategoryCatalog();
        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints).OfType<RouteEndpoint>().ToArray();
        var catalog = Assert.Single(endpoints);
        Assert.Equal("/api/v1/vehicle-categories", catalog.RoutePattern.RawText);
        Assert.Equal(new[] { "GET" }, catalog.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods);
    }

    [PostgresFact]
    public async Task ReadOnlyCatalogUsesLiveSessionsAndLeavesUnselectedWritesUnavailable()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var connection = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", connection.Database ?? "", StringComparison.Ordinal);
        connection.Database = "nuqla_catalog_read_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, connection.ConnectionString);
        await using var setup = new NuqlaDbContext(options.Options);
        var created = false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await DatabaseMigrator.MigrateAsync(setup);
            var enabled = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
            var disabled = new FleetCategory(Guid.NewGuid(), "Unavailable", 6, false, null);
            setup.AddRange(enabled, disabled);
            await setup.SaveChangesAsync();

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Nuqla"] = connection.ConnectionString;
            builder.AddNuqla();
            builder.Services.AddFleetCatalog();
            await using var app = builder.Build();
            app.UseExceptionHandler();
            app.UseRouting();
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();
            app.MapFleetCategoryCatalog();
            await app.StartAsync();
            var captain = await Seed(app, "captain");
            var rider = await Seed(app, "rider");
            var control = await Seed(app, "control", "cap-02.listCategories", "cap-02.updateCategory", "cap-02.reviewVehicle");
            var restricted = await Seed(app, "control");
            using var client = app.GetTestClient();
            const string categories = "/api/v1/vehicle-categories";
            using var anonymous = await Send(client, HttpMethod.Get, categories, null);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            foreach (var actor in new[] { captain, rider })
            {
                using var response = await Send(client, HttpMethod.Get, categories, actor.AccessToken);
                var category = Assert.Single((await Read<VehicleCategoryPage>(response)).Items);
                Assert.Equal(enabled.Id, category.Id);
                Assert.Equal(4, category.Seats);
                Assert.Equal(1L, category.Version);
            }
            using var listed = await Send(client, HttpMethod.Get, categories, control.AccessToken);
            Assert.Equal(2, (await Read<VehicleCategoryPage>(listed)).Items.Count);
            using var denied = await Send(client, HttpMethod.Get, categories, restricted.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            using var ownWrite = await Send(client, HttpMethod.Put, "/api/v1/captains/me/vehicle",
                captain.AccessToken, new VehicleInput(enabled.Id, "Make", "Model", "1234", "White", 4, 2020), "1");
            Assert.Equal(HttpStatusCode.NotFound, ownWrite.StatusCode);
            using var categoryWrite = await Send(client, HttpMethod.Put, categories + "/" + enabled.Id,
                control.AccessToken, new VehicleCategoryInput("Changed", 4, false, null), "1");
            Assert.Equal(HttpStatusCode.NotFound, categoryWrite.StatusCode);
            using var review = await Send(client, HttpMethod.Post, "/api/v1/vehicles/" + Guid.NewGuid() + "/decision",
                control.AccessToken, new { decision = "approve" }, "1", Guid.NewGuid().ToString("N"));
            Assert.Equal(HttpStatusCode.NotFound, review.StatusCode);
            await using (var db = new NuqlaDbContext(options.Options))
            {
                var account = await db.Set<UserAccount>().SingleAsync(a => a.Id == control.ActorId);
                account.SetPermissions([]);
                await db.SaveChangesAsync();
            }
            using var revoked = await Send(client, HttpMethod.Get, categories, control.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
            await using var verify = new NuqlaDbContext(options.Options);
            Assert.Equal(2, await verify.Set<FleetCategory>().CountAsync());
            var unchanged = await verify.Set<FleetCategory>().SingleAsync(c => c.Id == enabled.Id);
            Assert.True(unchanged.Enabled);
            Assert.Equal(1L, unchanged.Version);
            Assert.Empty(await verify.Set<RegisteredVehicle>().ToListAsync());
        }
        finally
        {
            if (created) await setup.Database.EnsureDeletedAsync();
        }
    }

    [PostgresFact]
    public async Task RealHttpCatalogEnforcesPermissionOwnershipAndInitialVersionRace()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var connection = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", connection.Database ?? "", StringComparison.Ordinal);
        connection.Database = "nuqla_fleet_" + Guid.NewGuid().ToString("N") + "_test";
        var cs = connection.ConnectionString;
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs);
        await using var setup = new NuqlaDbContext(options.Options);
        var created = false;
        try
        {
            // Start at the exact serial donor migration, not EnsureCreated:
            // qualify upgrades of an existing pricing/geography/identity database.
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await setup.GetService<IMigrator>().MigrateAsync("20261213042816_GeographyStorage");
            var account = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", DateTimeOffset.UtcNow);
            var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
                100, 200, 60, 0, 30, 10000, 1250, DateTimeOffset.UtcNow, true);
            var zone = new ServiceZone(Guid.NewGuid(), Guid.NewGuid(), "Upgrade zone",
                [new(15,44), new(15,45), new(16,45), new(16,44)], true, 10000);
            await using (var tx = await new EfUnitOfWork(setup).BeginAsync("fleet:upgrade-fixture", default))
            {
                setup.AddRange(account, tariff);
                new ZoneRepository(setup).Add(zone);
                await tx.CommitAsync(default);
            }
            await DatabaseMigrator.MigrateAsync(setup);
            await DatabaseMigrator.MigrateAsync(setup);
            Assert.Empty(await setup.Database.GetPendingMigrationsAsync());
            Assert.Equal(setup.Database.GetMigrations().ToArray(), (await setup.Database.GetAppliedMigrationsAsync()).ToArray());
            await using (var upgraded = new NuqlaDbContext(options.Options))
            {
                Assert.NotNull(await upgraded.Set<UserAccount>().FindAsync(account.Id));
                var storedTariff = await upgraded.Set<FareTariff>().FindAsync(tariff.Id, tariff.Version);
                Assert.NotNull(storedTariff);
                Assert.Equal(tariff.PerKilometer, storedTariff.PerKilometer);
                var storedZone = await new ZoneRepository(upgraded).GetAsync(zone.Id, default);
                Assert.NotNull(storedZone);
                Assert.Equal(zone.Version, storedZone.Version);
                Assert.True(storedZone.Contains(new(15.5,44.5)));
            }
            var enabled = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
            var disabled = new FleetCategory(Guid.NewGuid(), "Disabled", 4, false, null);
            setup.AddRange(enabled, disabled);
            await setup.SaveChangesAsync();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Nuqla"] = cs;
            builder.AddNuqla();
            builder.Services.AddFleetCatalog();
            var vehicleScope = new ScopedFleetVehicleReaderTests.ScopeSource();
            builder.Services.AddSingleton<IFleetVehicleReadAuthority>(vehicleScope);
            builder.Services.AddScopedFleetVehicleReader();
            var decisionAuthority = new HttpDecisionAuthority();
            builder.Services.AddSingleton<IFleetVehicleDecisionAuthority>(decisionAuthority);
            builder.Services.AddSingleton<IFleetApprovalAuthority>(decisionAuthority);
            builder.Services.AddFleetVehicleReview();
            var categoryAuthority = new CategoryAuthority();
            builder.Services.AddSingleton<IFleetCategoryAdministrationAuthority>(categoryAuthority);
            builder.Services.AddScopedFleetCategoryAdministration();
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication();
            app.UseRateLimiter(); app.UseAuthorization();
            app.MapFleetCategoryCatalog();
            app.MapOwnFleetVehicle();
            app.MapScopedFleetVehicleReader();
            app.MapFleetVehicleReview();
            app.MapScopedFleetCategoryAdministration();
            await app.StartAsync();
            var captain = await Seed(app, "captain");
            var other = await Seed(app, "captain");
            var rider = await Seed(app, "rider");
            var control = await Seed(app, "control", "cap-02.listCategories");
            var restricted = await Seed(app, "control");
            var fleetReader = await Seed(app, "control", "cap-02.listVehicles");
            var reviewer = await Seed(app, "control", "cap-02.reviewVehicle");
            var categoryAdmin = await Seed(app, "control", "cap-02.updateCategory");
            using var client = app.GetTestClient();
            const string categories = "/api/v1/vehicle-categories";
            const string vehicle = "/api/v1/captains/me/vehicle";
            var input = new VehicleInput(enabled.Id, "Make", "Model", "1234", "White", 4, 2020);
            using var anonymous = await Send(client, HttpMethod.Get, categories, null);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            using var denied = await Send(client, HttpMethod.Get, categories, restricted.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            using var listed = await Send(client, HttpMethod.Get, categories, rider.AccessToken);
            Assert.Equal(enabled.Id, Assert.Single((await Read<VehicleCategoryPage>(listed)).Items).Id);
            using var all = await Send(client, HttpMethod.Get, categories, control.AccessToken);
            Assert.Equal(2, (await Read<VehicleCategoryPage>(all)).Items.Count);
            using var forbidden = await Send(client, HttpMethod.Put, vehicle, rider.AccessToken, input, "1");
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            using var invalidVersion = await Send(client, HttpMethod.Put, vehicle, captain.AccessToken, input);
            Assert.Equal(HttpStatusCode.BadRequest, invalidVersion.StatusCode);
            using var inactive = await Send(client, HttpMethod.Put, vehicle, captain.AccessToken,
                input with { CategoryId = disabled.Id }, "1");
            Assert.Equal(HttpStatusCode.BadRequest, inactive.StatusCode);
            var races = await Task.WhenAll(
                Send(client, HttpMethod.Put, vehicle, captain.AccessToken, input, "1"),
                Send(client, HttpMethod.Put, vehicle, captain.AccessToken, input with { Plate = "9876" }, "1"));
            Vehicle registered;
            try
            {
                var winner = Assert.Single(races, r => r.StatusCode == HttpStatusCode.OK);
                Assert.Single(races, r => r.StatusCode == HttpStatusCode.PreconditionFailed);
                registered = await Read<Vehicle>(winner);
                Assert.Equal("\"2\"", winner.Headers.ETag?.Tag);
                Assert.Equal(captain.ActorId, registered.CaptainId);
                Assert.Equal("pending", registered.Status);
            }
            finally { foreach (var response in races) response.Dispose(); }

            using var otherVehicle = await Send(client, HttpMethod.Put, vehicle, other.AccessToken, input, "1");
            var second = await Read<Vehicle>(otherVehicle);
            Assert.NotEqual(registered.Id, second.Id);
            Assert.Equal(other.ActorId, second.CaptainId);
            using var updatedResponse = await Send(client, HttpMethod.Put, vehicle, captain.AccessToken,
                input with { Plate = "5555" }, "2");
            var updated = await Read<Vehicle>(updatedResponse);
            Assert.Equal(registered.Id, updated.Id);
            Assert.Equal(3L, updated.Version);
            var city = Guid.NewGuid();
            var facts = new FleetVehicleScope(updated.Id, captain.ActorId, city, enabled.Id,
                "pending", updated.Version, updated.Version, 1);
            vehicleScope.Page = [facts];
            vehicleScope.Current = facts;
            var path = $"/api/v1/vehicles?cityId={city}&categoryId={enabled.Id}&documentStatus=pending&limit=1";
            using var staffDenied = await Send(client, HttpMethod.Get, path, restricted.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden, staffDenied.StatusCode);
            using var riderDenied = await Send(client, HttpMethod.Get, path, rider.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden, riderDenied.StatusCode);
            using var staffAllowed = await Send(client, HttpMethod.Get, path, fleetReader.AccessToken);
            var staffPage = await Read<VehiclePage>(staffAllowed);
            Assert.Equal(updated.Id, Assert.Single(staffPage.Items).Id);
            Assert.Equal(new FleetVehicleFilter(city, enabled.Id, "pending"), vehicleScope.Filter);
            Assert.Null(staffPage.NextCursor);
            vehicleScope.Current = null;
            using var revoked = await Send(client, HttpMethod.Get, path, fleetReader.AccessToken);
            Assert.Equal(HttpStatusCode.Conflict, revoked.StatusCode);
            var reviewPath = $"/api/v1/vehicles/{updated.Id}/decision";
            var key = Guid.NewGuid().ToString("N");
            var decision = new Decision("approve", "verified");
            decisionAuthority.VehicleId = updated.Id;
            decisionAuthority.CaptainId = captain.ActorId;
            decisionAuthority.ReviewerId = reviewer.ActorId;
            using var reviewDenied = await Send(client, HttpMethod.Post, reviewPath, fleetReader.AccessToken, decision, "3", key);
            Assert.Equal(HttpStatusCode.Forbidden, reviewDenied.StatusCode);
            using var scopeDenied = await Send(client, HttpMethod.Post, reviewPath, reviewer.AccessToken, decision, "3", key);
            Assert.Equal(HttpStatusCode.Forbidden, scopeDenied.StatusCode);
            decisionAuthority.Access = true;
            using var missingKey = await Send(client, HttpMethod.Post, reviewPath, reviewer.AccessToken, decision, "3");
            Assert.Equal(HttpStatusCode.BadRequest, missingKey.StatusCode);
            using var evidenceDenied = await Send(client, HttpMethod.Post, reviewPath, reviewer.AccessToken, decision, "3", key);
            Assert.Equal(HttpStatusCode.Conflict, evidenceDenied.StatusCode);
            decisionAuthority.Verified = true;
            decisionAuthority.Approved = true;
            using var accepted = await Send(client, HttpMethod.Post, reviewPath, reviewer.AccessToken, decision, "3", key);
            var approved = await Read<Vehicle>(accepted);
            Assert.Equal("approved", approved.Status);
            Assert.Equal(4L, approved.Version);
            using var replay = await Send(client, HttpMethod.Post, reviewPath, reviewer.AccessToken, decision, "3", key);
            Assert.Equal(approved, await Read<Vehicle>(replay));
            Assert.Equal(1, decisionAuthority.Consumed);
            using var changed = await Send(client, HttpMethod.Post, reviewPath, reviewer.AccessToken, new Decision("reject", "changed"), "3", key);
            Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
            decisionAuthority.Access = false;
            using var blockedReplay = await Send(client, HttpMethod.Post, reviewPath, reviewer.AccessToken, decision, "3", key);
            Assert.Equal(HttpStatusCode.Forbidden, blockedReplay.StatusCode);
            categoryAuthority.ActorId = categoryAdmin.ActorId;
            categoryAuthority.CategoryId = enabled.Id;
            var categoryPath = $"/api/v1/vehicle-categories/{enabled.Id}";
            var categoryInput = new VehicleCategoryInput("Economy updated", 4, false, "review required");
            using var categoryRoleDenied = await Send(client, HttpMethod.Put, categoryPath, reviewer.AccessToken, categoryInput, "1");
            Assert.Equal(HttpStatusCode.Forbidden, categoryRoleDenied.StatusCode);
            using var categoryScopeDenied = await Send(client, HttpMethod.Put, categoryPath, categoryAdmin.AccessToken, categoryInput, "1");
            Assert.Equal(HttpStatusCode.Forbidden, categoryScopeDenied.StatusCode);
            categoryAuthority.Access = true;
            using var noApproval = await Send(client, HttpMethod.Put, categoryPath, categoryAdmin.AccessToken, categoryInput, "1");
            Assert.Equal(HttpStatusCode.Forbidden, noApproval.StatusCode);
            categoryAuthority.Approved = true;
            using var wrongRevision = await Send(client, HttpMethod.Put, categoryPath, categoryAdmin.AccessToken, categoryInput, "2");
            Assert.Equal(HttpStatusCode.PreconditionFailed, wrongRevision.StatusCode);
            using var categoryAccepted = await Send(client, HttpMethod.Put, categoryPath, categoryAdmin.AccessToken, categoryInput, "1");
            var changedCategory = await Read<VehicleCategory>(categoryAccepted);
            Assert.Equal(2L, changedCategory.Version);
            Assert.False(changedCategory.Enabled);
            Assert.Equal(new FleetCategoryChange(enabled.Id, 1, new("Economy", 4, true), categoryInput), categoryAuthority.LastChange);
            using var categoryStale = await Send(client, HttpMethod.Put, categoryPath, categoryAdmin.AccessToken, categoryInput, "1");
            Assert.Equal(HttpStatusCode.PreconditionFailed, categoryStale.StatusCode);
            await using var verify = new NuqlaDbContext(options.Options);
            Assert.Equal("5555", (await verify.Set<RegisteredVehicle>().SingleAsync(v => v.CaptainId == captain.ActorId)).Plate);
            Assert.Equal("1234", (await verify.Set<RegisteredVehicle>().SingleAsync(v => v.CaptainId == other.ActorId)).Plate);
            Assert.False((await verify.Set<FleetCategory>().SingleAsync(c => c.Id == enabled.Id)).Enabled);
        }
        finally
        {
            if (created) await setup.Database.EnsureDeletedAsync();
        }
    }

    private sealed class CategoryAuthority : IFleetCategoryAdministrationAuthority
    {
        public Guid ActorId { get; set; }
        public Guid CategoryId { get; set; }
        public bool Access { get; set; }
        public bool Approved { get; set; }
        public FleetCategoryChange? LastChange { get; private set; }
        public Task<bool> CanAccessAsync(AuthenticatedActor actor, Guid id, CancellationToken ct) =>
            Task.FromResult(Access && actor.Id == ActorId && id == CategoryId);
        public Task<bool> AuthorizeAndStageAuditAsync(AuthenticatedActor actor, FleetCategoryChange change, CancellationToken ct)
        {
            LastChange = change;
            return Task.FromResult(Access && Approved && actor.Id == ActorId && change.CategoryId == CategoryId);
        }
    }

    private sealed class HttpDecisionAuthority : IFleetVehicleDecisionAuthority, IFleetApprovalAuthority
    {
        public Guid VehicleId { get; set; }
        public Guid CaptainId { get; set; }
        public Guid ReviewerId { get; set; }
        public bool Access { get; set; }
        public bool Verified { get; set; }
        public bool Approved { get; set; }
        public int Consumed { get; private set; }
        public Task<bool> CanAccessAsync(AuthenticatedActor actor, Guid id, CancellationToken ct) =>
            Task.FromResult(Access && actor.Id == ReviewerId && id == VehicleId);
        public Task<bool> AuthorizeAndStageAuditAsync(AuthenticatedActor actor, FleetVehicleReviewFacts facts, CancellationToken ct)
        {
            var allowed = Access && Approved && actor.Id == ReviewerId && facts.VehicleId == VehicleId &&
                facts.CaptainId == CaptainId && facts.VehicleVersion == 3 && facts.DetailsVersion == 3 && facts.Approve;
            if (allowed) Consumed++;
            return Task.FromResult(allowed);
        }
        public Task<bool> CaptainApprovedAsync(Guid id, CancellationToken ct) => Task.FromResult(id == CaptainId);
        public Task<bool> VehicleDocumentsVerifiedAsync(Guid captain, Guid vehicle, long version, CancellationToken ct) =>
            Task.FromResult(Verified && captain == CaptainId && vehicle == VehicleId && version == 3);
    }

    private static async Task<Session> Seed(WebApplication app, string role, params string[] permissions)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var account = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), role, DateTimeOffset.UtcNow);
        if (role == "control") account.SetPermissions(permissions);
        db.Add(account);
        var session = scope.ServiceProvider.GetRequiredService<SessionService>().Create(account);
        await db.SaveChangesAsync();
        return session;
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method,
        string path, string? token, object? body = null, string? version = null, string? key = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (version is not null) request.Headers.TryAddWithoutValidation("If-Match", version);
        if (key is not null) request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        return await client.SendAsync(request);
    }

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return Wire.Decode<T>(await response.Content.ReadAsStringAsync());
    }
}
