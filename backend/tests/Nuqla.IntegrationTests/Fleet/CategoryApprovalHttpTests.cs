using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Nuqla.Api.Composition;
using Nuqla.Api.Fleet;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Fleet;

/// <summary>The real host composition: a category changes only after a second person
/// agrees, and vehicles that still meet it keep working.</summary>
public sealed class CategoryApprovalHttpTests
{
    [PostgresFact]
    public async Task ASecondPersonAppliesTheChangeAndFittingVehiclesKeepTheirApproval()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_category_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero) };
        UserAccount Control(string name)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null);
            account.SetPermissions(["cap-02.listCategories", "cap-02.updateCategory", "cap-02.requestCategoryApproval"]);
            return account;
        }
        var owner = Control("owner"); var second = Control("second"); var third = Control("third"); var reader = Control("reader");
        reader.SetPermissions(["cap-02.listCategories"]);
        var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        RegisteredVehicle Car(int seats, bool approved = true)
        {
            var vehicle = new RegisteredVehicle(Guid.NewGuid(), Guid.NewGuid(), category, "Toyota", "Corolla", Guid.NewGuid().ToString("N"), "White", seats, 2020);
            if (approved) vehicle.Review(1, true, category, true);
            return vehicle;
        }
        var small = Car(4); var large = Car(6); var waiting = Car(6, false);
        UserAccount[] drivers = [.. new[] { small, large, waiting }.Select(v => new UserAccount(v.CaptainId, IdentityTestHost.Phone(), "captain", clock.Now))];
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, second, third, reader, category, small, large, waiting);
                db.AddRange(drivers.AsEnumerable<object>());
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", OperationAuthorization.AllControlPermissions(), clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 1)).Id;
                foreach (var (member, city) in new[] { (second, global::RouteRegistrationTests.TestCity), (third, Guid.NewGuid()), (reader, Guid.NewGuid()) })
                    db.Add(new StaffAssignment(member.Id, role, city, member.FullName + "@example.test", owner.Id, clock.Now));
                await db.SaveChangesAsync();
            }
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            var settings = global::RouteRegistrationTests.QualificationSettings();
            settings["ConnectionStrings:Nuqla"] = cs.ConnectionString;
            global::RouteRegistrationTests.EnableDocuments(settings);
            global::RouteRegistrationTests.EnableJoining(settings);
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddNuqla();
            builder.Services.AddFleetCatalog();
            Nuqla.Api.Support.SupportServiceRegistration.AddSupportRepository(builder.Services);
            builder.Services.RemoveAll<TimeProvider>();
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>();
            var composition = CashCycleComposition.Configure(builder);
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
            composition.Map(app);
            app.MapFleetCategoryCatalog();
            await app.StartAsync();
            var tokens = new Dictionary<Guid, string>();
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
                foreach (var account in await db.Set<UserAccount>().ToListAsync()) tokens[account.Id] = sessions.Create(account).AccessToken;
                await db.SaveChangesAsync();
            }
            using var client = app.GetTestClient();
            var wire = WireValidator.FromEmbeddedContract();
            async Task<HttpResponseMessage> Send(HttpMethod method, string path, UserAccount who, object? body = null, long? version = null, string? key = null)
            {
                using var request = new HttpRequestMessage(method, "/api/v1/vehicle-categories" + path);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens[who.Id]);
                if (method == HttpMethod.Post) request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString("N"));
                if (version is { } v) request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
                if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
                return await client.SendAsync(request);
            }
            async Task<T> Ok<T>(Task<HttpResponseMessage> pending)
            {
                using var response = await pending;
                var text = await response.Content.ReadAsStringAsync();
                Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
                return wire.Decode<T>(text);
            }
            async Task Refused(int status, Task<HttpResponseMessage> pending)
            {
                using var response = await pending;
                Assert.True(status == (int)response.StatusCode, $"{status} != {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            }
            async Task<VehicleCategory> Read(UserAccount who) => Assert.Single((await Ok<VehicleCategoryPage>(Send(HttpMethod.Get, "", who))).Items);
            async Task<(VehicleApproval State, long Version)> Eligible(RegisteredVehicle vehicle)
            {
                await using var db = Context();
                var stored = await db.Set<RegisteredVehicle>().AsNoTracking().SingleAsync(v => v.Id == vehicle.Id);
                return (stored.Eligibility(await db.Set<FleetCategory>().AsNoTracking().SingleAsync(), true).Approval, stored.Version);
            }
            string path = $"/{category.Id}", request = path + "/approval-requests";
            var renamed = new VehicleCategoryInput("Saver", 4, true);
            await Refused(403, Send(HttpMethod.Post, request, reader, renamed, 1));
            await Refused(400, Send(HttpMethod.Post, request, second, renamed with { Name = " Economy " }, 1));
            await Refused(400, Send(HttpMethod.Post, request, second, renamed with { Seats = 0 }, 1));
            await Refused(412, Send(HttpMethod.Post, request, second, renamed, 2));
            await Refused(403, Send(HttpMethod.Put, path, owner, renamed, 1));

            // Two city staff cannot change a category of every city without the general administration.
            await Ok<Approval>(Send(HttpMethod.Post, request, second, renamed, 1));
            Assert.Null((await Read(reader)).PendingChange);
            var pending = (await Read(third)).PendingChange!;
            Assert.Equal((renamed, "second", 0), (pending.Input, pending.RequesterName, pending.VehiclesToReview));
            await Refused(403, Send(HttpMethod.Put, path, third, renamed, 1));
            await Refused(403, Send(HttpMethod.Put, path, second, renamed, 1));
            await Refused(403, Send(HttpMethod.Put, path, owner, renamed with { Seats = 3 }, 1));
            var saved = await Ok<VehicleCategory>(Send(HttpMethod.Put, path, owner, renamed, 1));
            Assert.Equal(("Saver", 2L), (saved.Name, saved.Version));
            Assert.Equal((VehicleApproval.Approved, 3L), await Eligible(small));
            Assert.Equal((VehicleApproval.Approved, 3L), await Eligible(large));
            Assert.Equal((VehicleApproval.Pending, 1L), await Eligible(waiting));

            // More seats leave out only the vehicles that are too small, and say so first.
            var wider = renamed with { Seats = 6 };
            await Ok<Approval>(Send(HttpMethod.Post, request, owner, wider, 2));
            Assert.Equal(1, (await Read(second)).PendingChange!.VehiclesToReview);
            await Ok<VehicleCategory>(Send(HttpMethod.Put, path, second, wider, 2));
            Assert.Equal((VehicleApproval.Disabled, 4L), await Eligible(small));
            Assert.Equal((VehicleApproval.Approved, 4L), await Eligible(large));

            // New requirements send every vehicle back to staff, who can approve it again.
            var clean = wider with { VehicleRequirements = "Clean" };
            await Ok<Approval>(Send(HttpMethod.Post, request, owner, clean, 3));
            await Ok<VehicleCategory>(Send(HttpMethod.Put, path, second, clean, 3));
            Assert.Equal((VehicleApproval.Pending, 5L), await Eligible(large));
            await using (var db = Context())
            {
                var again = await db.Set<RegisteredVehicle>().SingleAsync(v => v.Id == large.Id);
                again.Review(5, true, await db.Set<FleetCategory>().AsNoTracking().SingleAsync(), true);
                await db.SaveChangesAsync();
            }
            Assert.Equal((VehicleApproval.Approved, 6L), await Eligible(large));

            // A pause and the return are told to the captains who can work again, and to nobody else.
            async Task<string[]> Told(RegisteredVehicle vehicle)
            {
                await using var db = Context();
                return [.. await db.Set<RecipientNotice>().Where(n => n.RecipientId == vehicle.CaptainId).OrderBy(n => n.CreatedAt).ThenBy(n => n.Kind)
                    .Select(n => n.Kind).ToListAsync()];
            }
            Assert.Equal(["category.review"], await Told(small));
            Assert.Equal(["category.review"], await Told(large));
            clock.Now += TimeSpan.FromMinutes(1);
            await Ok<Approval>(Send(HttpMethod.Post, request, owner, clean with { Enabled = false }, 4));
            await Ok<VehicleCategory>(Send(HttpMethod.Put, path, second, clean with { Enabled = false }, 4));
            Assert.Equal((VehicleApproval.Disabled, 7L), await Eligible(large));
            clock.Now += TimeSpan.FromMinutes(1);
            await Ok<Approval>(Send(HttpMethod.Post, request, owner, clean, 5));
            await Ok<VehicleCategory>(Send(HttpMethod.Put, path, second, clean, 5));
            Assert.Equal((VehicleApproval.Approved, 8L), await Eligible(large));
            Assert.Equal(["category.review", "category.paused", "category.resumed"], await Told(large));
            Assert.Equal(["category.review"], await Told(small));
            Assert.Empty(await Told(waiting));

            // Not while a trip looks for a captain.
            var stricter = wider with { VehicleRequirements = "Air conditioning" };
            await Ok<Approval>(Send(HttpMethod.Post, request, owner, stricter, 6));
            var trip = Guid.NewGuid(); var zone = Guid.NewGuid(); var rider = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", clock.Now);
            await using (var db = Context())
            {
                await using var tx = await db.Database.BeginTransactionAsync();
                var tariff = new FareTariff(Guid.NewGuid(), zone, category.Id, 1, 100, 200, 60, 0, 30, 10000, 1250, clock.Now, true);
                var quote = FareCalculator.Issue(rider.Id, Guid.NewGuid(), Guid.NewGuid(), zone, category.Id, 4, 1500, 90, false, tariff, clock.Now, TimeSpan.FromMinutes(5));
                quote.BindRouteEvidence(new(zone, 1, 10000, zone, 1, 10000, 4, 12.4, 44.2, 12.5, 44.3, clock.Now));
                var presentation = new FareQuotePresentation(quote, new(new(quote.PickupId, "Pickup", "Pickup", 12.4, 44.2),
                    new(quote.DestinationId, "Destination", "Destination", 12.5, 44.3), "Saver", 45, 60));
                quote.MarkConsumed(trip, clock.Now.AddSeconds(1));
                db.AddRange(rider, tariff, quote, presentation, TripLifecycle.CreateSearching(trip, rider.Id, InitialCashPolicy.MethodId, quote));
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            await Refused(409, Send(HttpMethod.Put, path, second, stricter, 6));
            Assert.Equal((VehicleApproval.Approved, 8L), await Eligible(large));
            Assert.NotNull((await Read(second)).PendingChange);
            await using (var db = Context())
            {
                Assert.Equal([.. Enumerable.Repeat("category.propose", 6), .. Enumerable.Repeat("category.update", 5)],
                    (await db.Set<AuditEntry>().Where(a => a.ResourceType == "category").Select(a => a.Action).ToListAsync()).Order(StringComparer.Ordinal));
            }
            await app.StopAsync();
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var db = Context();
            await db.Database.EnsureDeletedAsync();
        }
    }
}
