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
using Nuqla.Api.Composition;
using Nuqla.Api.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Npgsql;

namespace Nuqla.IntegrationTests.Geography;

public sealed class GeographyPostgresTests
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();

    [Fact]
    public void Geography_migration_matches_production_model_and_follows_pricing()
    {
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, "Host=localhost;Database=nuqla_test;Username=nuqla_test");
        using var db = new NuqlaDbContext(options.Options);
        var migrations = db.Database.GetMigrations().ToArray();
        var pricingIndex = Array.IndexOf(migrations, "20261213042126_PricingRouteEvidence");
        Assert.True(pricingIndex >= 0);
        Assert.Equal("20261213042816_GeographyStorage", migrations[pricingIndex + 1]);
        Assert.False(db.Database.HasPendingModelChanges());
        var script = db.Database.GenerateCreateScript();
        Assert.Contains("geography.captain_locations", script);
        Assert.Contains("geography.service_zones", script);
        Assert.Contains("ck_captain_location_sequence", script);
        Assert.Contains("ck_service_zone_polygon", script);
    }

    [PostgresFact]
    public async Task Real_http_and_postgresql_enforce_location_races_and_zone_authorization()
    {
        var source = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(source));
        var cs = new NpgsqlConnectionStringBuilder(source);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        // Never create or modify geography tables in the shared test database.
        // A random private database is created and removed by this test only.
        cs.Database = "nuqla_map_" + Guid.NewGuid().ToString("N") + "_test";
        var connection = cs.ConnectionString;
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, connection);
        await using var setup = new NuqlaDbContext(options.Options);
        var created = false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            // Apply the precise donor baseline first, then upgrade it in place.
            var migrator = setup.GetService<IMigrator>();
            await migrator.MigrateAsync("20261213042126_PricingRouteEvidence");
            var existingAccount = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", DateTimeOffset.UtcNow);
            var existingTariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
                100, 200, 60, 0, 30, 10000, 1250, DateTimeOffset.UtcNow, true);
            setup.Add(existingAccount);
            setup.Add(existingTariff);
            await setup.SaveChangesAsync();
            await DatabaseMigrator.MigrateAsync(setup);
            await DatabaseMigrator.MigrateAsync(setup);
            Assert.Empty(await setup.Database.GetPendingMigrationsAsync());
            Assert.Equal(setup.Database.GetMigrations().ToArray(), (await setup.Database.GetAppliedMigrationsAsync()).ToArray());
            await using (var upgraded = new NuqlaDbContext(options.Options))
            {
                Assert.NotNull(await upgraded.Set<UserAccount>().FindAsync(existingAccount.Id));
                var tariff = await upgraded.Set<FareTariff>().FindAsync(existingTariff.Id, existingTariff.Version);
                Assert.NotNull(tariff);
                Assert.Equal(existingTariff.PerKilometer, tariff.PerKilometer);
            }
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Nuqla"] = connection;
            builder.AddNuqla();
            builder.Services.AddGeographyTracking(new LocationAcceptancePolicy(
                TimeSpan.FromMinutes(2), TimeSpan.Zero, 100));
            await using var app = builder.Build();
            app.UseExceptionHandler();
            app.UseRouting();
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();
            app.MapGeographyTracking();
            await app.StartAsync();

            var captain = await SeedSession(app, "captain");
            var other = await SeedSession(app, "captain");
            var rider = await SeedSession(app, "rider");
            var admin = await SeedSession(app, "control", "map-01.createZone", "map-01.updateZone", "map-01.listZones");
            var restricted = await SeedSession(app, "control");
            using var client = app.GetTestClient();
            const string location = "/api/v1/captains/me/location";
            var now = DateTimeOffset.UtcNow;
            var update = new LocationUpdate(new(15.35, 44.2), now, 10, 1);

            using var anonymous = await Send(client, HttpMethod.Post, location, null, update);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            using var denied = await Send(client, HttpMethod.Post, location, rider.AccessToken, update);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            var simultaneous = await Task.WhenAll(
                Send(client, HttpMethod.Post, location, captain.AccessToken, update),
                Send(client, HttpMethod.Post, location, captain.AccessToken, update));
            try
            {
                Assert.Single(simultaneous, r => r.StatusCode == HttpStatusCode.NoContent);
                Assert.Single(simultaneous, r => r.StatusCode == HttpStatusCode.Conflict);
            }
            finally { foreach (var response in simultaneous) response.Dispose(); }
            using var accepted = await Send(client, HttpMethod.Post, location, other.AccessToken, update with {Sequence = 4});
            Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
            using var stale = await Send(client, HttpMethod.Post, location, captain.AccessToken, update with {Sequence = 2, RecordedAt = now.AddMinutes(-3)});
            Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
            using var invalid = await Send(client, HttpMethod.Post, location, captain.AccessToken, update with {Sequence = 2, AccuracyMeters = -1});
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

            const string zones = "/api/v1/zones";
            var input = new ZoneInput("Test zone", [new(15,44), new(15,45), new(16,45), new(16,44)], true, Guid.NewGuid(), 10000);
            var key = Guid.NewGuid().ToString("N");
            using var restrictedCreate = await Send(client, HttpMethod.Post, zones, restricted.AccessToken, input, key: key);
            Assert.Equal(HttpStatusCode.Forbidden, restrictedCreate.StatusCode);
            using var createdZone = await Send(client, HttpMethod.Post, zones, admin.AccessToken, input, key: key);
            var zone = await Read<Zone>(createdZone);
            Assert.Equal("\"1\"", createdZone.Headers.ETag?.Tag);
            using var replay = await Send(client, HttpMethod.Post, zones, admin.AccessToken, input, key: key);
            Assert.Equal(zone.Id, (await Read<Zone>(replay)).Id);
            using var mismatch = await Send(client, HttpMethod.Post, zones, admin.AccessToken, input with {Name = "Other"}, key: key);
            Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
            var route = zones + "/" + zone.Id;
            var competing = await Task.WhenAll(
                Send(client, HttpMethod.Put, route, admin.AccessToken, input with {Name = "A"}, version: "1"),
                Send(client, HttpMethod.Put, route, admin.AccessToken, input with {Name = "B"}, version: "1"));
            try
            {
                Assert.Single(competing, r => r.StatusCode == HttpStatusCode.OK);
                Assert.Single(competing, r => r.StatusCode == HttpStatusCode.PreconditionFailed);
            }
            finally { foreach (var response in competing) response.Dispose(); }
            using var unauthorizedList = await Send(client, HttpMethod.Get, zones, rider.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden, unauthorizedList.StatusCode);
            using var listing = await Send(client, HttpMethod.Get, zones + "?cityId=" + input.CityId, admin.AccessToken);
            var listed = Assert.Single((await Read<ZonePage>(listing)).Items);
            Assert.Equal(2, listed.Version);

            await using var verify = new NuqlaDbContext(options.Options);
            var tracking = new TrackingRepository(verify);
            Assert.Equal(1, (await tracking.GetLatestAsync(captain.ActorId, default))!.Sequence);
            Assert.Equal(4, (await tracking.GetLatestAsync(other.ActorId, default))!.Sequence);
            Assert.Null(await tracking.GetLatestAsync(rider.ActorId, default));
            var storedZone = await new ZoneRepository(verify).GetAsync(zone.Id, default);
            Assert.NotNull(storedZone);
            Assert.True(storedZone.Contains(new(15.5, 44.5)));
            Assert.Equal(2, storedZone.Version);
        }
        finally
        {
            if (created) await setup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<Session> SeedSession(WebApplication app, string role, params string[] permissions)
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

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path,
        string? token, object? body = null, string? key = null, string? version = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        if (version is not null) request.Headers.TryAddWithoutValidation("If-Match", version);
        return await client.SendAsync(request);
    }

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return Wire.Decode<T>(await response.Content.ReadAsStringAsync());
    }
}
