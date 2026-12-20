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
using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Authorization;

/// <summary>Staff find the riders of their city, read real counts, and suspend or restore
/// an account through the real host. A suspended rider is signed out and cannot book.</summary>
public sealed class RiderAdministrationHttpTests
{
    private static readonly string[] Staff = ["cus-01.listRiders", "cus-01.getRider", "id-02.changeRiderAccount", "eng-02.listTickets"];

    [PostgresFact]
    public async Task StaffManageOnlyTheRidersOfTheirCity()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_riders_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero) };
        UserAccount Control(string name)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null);
            account.SetPermissions(Staff);
            return account;
        }
        UserAccount Person(string role, string name, string phone)
        {
            var account = new UserAccount(Guid.NewGuid(), phone, role, clock.Now);
            account.UpdateProfile(name, null, null);
            return account;
        }
        var owner = Control("owner"); var near = Control("near"); var far = Control("far");
        var reader = Control("reader"); reader.SetPermissions(["cus-01.listRiders", "cus-01.getRider"]);
        var rider = Person("rider", "Rider Name", "+967770000001"); var captain = Person("captain", "Captain Name", "+967770000002");
        var stranger = Person("rider", "Stranger", "+967770000003");
        var zone = new ServiceZone(Guid.NewGuid(), global::RouteRegistrationTests.TestCity, "Sanaa",
            [new(15.2, 44.1), new(15.2, 44.5), new(15.6, 44.5), new(15.6, 44.1)], true, 10000, 1);
        var tariff = new FareTariff(Guid.NewGuid(), zone.Id, Guid.NewGuid(), 1, 100, 200, 60, 0, 30, 10000, 1250, clock.Now, true);
        var tripId = Guid.NewGuid();
        var quote = FareCalculator.Issue(rider.Id, Guid.NewGuid(), Guid.NewGuid(), zone.Id, tariff.CategoryId, 4, 15000, 900, false, tariff, clock.Now, TimeSpan.FromMinutes(5));
        quote.BindRouteEvidence(new(zone.Id, 1, 10000, zone.Id, 1, 10000, 1, 15.35, 44.2, 15.4, 44.3, clock.Now));
        quote.MarkConsumed(tripId, clock.Now);
        var trip = TripLifecycle.CreateSearching(tripId, rider.Id, InitialCashPolicy.MethodId, quote);
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, near, far, reader, rider, captain, stranger);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", OperationAuthorization.AllControlPermissions(), clock.Now, default);
                await db.SaveChangesAsync();
                await using (var tx = await new EfUnitOfWork(db).BeginAsync("riders-test", default))
                {
                    new ZoneRepository(db).Add(zone);
                    db.AddRange(tariff, quote, trip);
                    db.Add(new SupportTicket(rider.Id, TicketRequesterRole.Rider, "Question", "other", "Where is my receipt?", clock.Now, tripId));
                    db.Add(new SupportTicket(stranger.Id, TicketRequesterRole.Rider, "Other", "other", "Hello there", clock.Now));
                    await tx.CommitAsync(default);
                }
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 1)).Id;
                foreach (var (member, city) in new[] { (near, global::RouteRegistrationTests.TestCity), (reader, global::RouteRegistrationTests.TestCity), (far, Guid.NewGuid()) })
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
            // Phones register without the push company, which only sending needs.
            builder.Services.AddScoped(s => new Nuqla.Infrastructure.Messaging.PushDeviceService(s.GetRequiredService<NuqlaDbContext>(), s.GetRequiredService<IUnitOfWork>(), clock));
            var composition = CashCycleComposition.Configure(builder);
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
            composition.Map(app); Nuqla.Api.Messaging.MessagingComposition.MapPush(app);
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
            async Task<HttpResponseMessage> Send(HttpMethod method, string path, UserAccount? who, object? body = null, long? version = null, string? key = null)
            {
                using var request = new HttpRequestMessage(method, "/api/v1" + path);
                if (who is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens[who.Id]);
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

            // A phone belongs to whoever signed in on it last, and only riders and captains register one.
            const string devices = "/notifications/devices/current"; var phone = new PushDeviceInput(new string('a', 40), "android");
            await Refused(401, Send(HttpMethod.Put, devices, null, phone));
            await Refused(403, Send(HttpMethod.Put, devices, near, phone));
            await Refused(400, Send(HttpMethod.Put, devices, rider, phone with { Token = "short" }));
            await Refused(400, Send(HttpMethod.Put, devices, rider, phone with { Platform = "desktop" }));
            foreach (var person in new[] { rider, rider, captain }) await Refused(204, Send(HttpMethod.Put, devices, person, phone));
            await using (var db = Context()) Assert.Equal(captain.Id, (await db.Set<PushDevice>().SingleAsync()).ActorId);

            // The rider travelled in the first city only; the one without a trip is open to every city.
            var all = await Ok<RiderAdminSummaryPage>(Send(HttpMethod.Get, "/riders", near));
            Assert.Equal(["Rider Name", "Stranger"], all.Items.Select(r => r.Profile.FullName).Order(StringComparer.Ordinal));
            Assert.Equal(["Stranger"], (await Ok<RiderAdminSummaryPage>(Send(HttpMethod.Get, "/riders", far))).Items.Select(r => r.Profile.FullName));
            await Refused(404, Send(HttpMethod.Get, $"/riders/{rider.Id}", far));
            await Refused(404, Send(HttpMethod.Get, $"/riders/{captain.Id}", near));
            await Refused(403, Send(HttpMethod.Get, "/riders", rider));
            var first = await Ok<RiderAdminSummaryPage>(Send(HttpMethod.Get, "/riders?limit=1", near));
            var second = await Ok<RiderAdminSummaryPage>(Send(HttpMethod.Get, $"/riders?limit=1&cursor={first.NextCursor}", near));
            Assert.Null(second.NextCursor);
            Assert.NotEqual(Assert.Single(first.Items).Profile.Id, Assert.Single(second.Items).Profile.Id);
            await Refused(400, Send(HttpMethod.Get, "/riders?cursor=x", near));
            await Refused(400, Send(HttpMethod.Get, "/riders?status=unknown", near));

            var detail = await Ok<RiderAdminSummary>(Send(HttpMethod.Get, $"/riders/{rider.Id}", near));
            Assert.Equal((1, 0, 1), (detail.TripCount, detail.CancelledTripCount, detail.OpenTicketCount));
            Assert.Null(detail.Wallet); Assert.Null(detail.Rating); Assert.Null(detail.Profile.EmergencyPhone);
            async Task<string[]> Find(string query) => [.. (await Ok<RiderAdminSummaryPage>(Send(HttpMethod.Get, "/riders?" + query, near))).Items.Select(r => r.Profile.FullName)];
            Assert.Equal(["Rider Name"], await Find("query=rider%20n"));
            Assert.Equal(["Rider Name"], await Find("query=70000001"));
            Assert.Equal(["Rider Name"], await Find("query=" + detail.ReferenceNumber.ToLowerInvariant()));
            Assert.Empty(await Find("query=%25"));
            Assert.Equal(["Rider Name"], await Find("cityId=" + global::RouteRegistrationTests.TestCity));
            Assert.Empty(await Find("status=suspended"));
            Assert.Equal("Question", Assert.Single((await Ok<TicketPage>(Send(HttpMethod.Get, $"/tickets?requesterId={rider.Id}", near))).Items).Subject);

            // A running request keeps the account usable until it ends.
            var actions = $"/riders/{rider.Id}/account-actions";
            var suspend = new AccountAction("suspend", "misconduct", clock.Now.AddDays(1), "Two complaints");
            await Refused(409, Send(HttpMethod.Post, actions, near, suspend, detail.Profile.Version));
            await using (var db = Context()) 
            {
                var t = await db.Set<TripLifecycle>().SingleAsync();
                t.Assign(1, captain.Id, Guid.NewGuid(), clock.Now); t.MarkArriving(2, captain.Id, clock.Now); t.MarkArrived(3, captain.Id, clock.Now);
                t.MarkStarted(4, captain.Id, clock.Now);
                clock.Now = clock.Now.AddMinutes(9);
                t.MarkCompleted(5, captain.Id, new(tripId, 5, Guid.NewGuid(), Guid.NewGuid(), 15000, 500, false, clock.Now), tariff, clock.Now);
                await db.SaveChangesAsync();
            }
            await Refused(403, Send(HttpMethod.Post, actions, far, suspend, detail.Profile.Version));
            await Refused(403, Send(HttpMethod.Post, actions, rider, suspend, detail.Profile.Version));
            await Refused(403, Send(HttpMethod.Post, actions, reader, suspend, detail.Profile.Version));
            await Refused(412, Send(HttpMethod.Post, actions, near, suspend, detail.Profile.Version + 1));
            await Refused(400, Send(HttpMethod.Post, actions, near, suspend with { ReasonCode = "made_up" }, detail.Profile.Version));
            await Ok<TicketPage>(Send(HttpMethod.Get, "/tickets", rider));
            var key = Guid.NewGuid().ToString("N");
            var suspended = await Ok<Profile>(Send(HttpMethod.Post, actions, near, suspend, detail.Profile.Version, key));
            Assert.Equal("suspended", suspended.Status);
            Assert.Equal(suspended.Version, (await Ok<Profile>(Send(HttpMethod.Post, actions, near, suspend, detail.Profile.Version, key))).Version);
            await Refused(401, Send(HttpMethod.Get, "/tickets", rider));
            Assert.Equal(["Rider Name"], await Find("status=suspended"));
            await Refused(409, Send(HttpMethod.Post, actions, near, suspend, suspended.Version));

            var restore = new AccountAction("reactivate", "review_completed");
            Assert.Equal("active", (await Ok<Profile>(Send(HttpMethod.Post, actions, near, restore, suspended.Version))).Status);
            await using (var db = Context())
            {
                Assert.False(await db.Set<AccountSuspension>().AnyAsync());
                var audit = await db.Set<AuditEntry>().Where(x => x.ResourceType == "rider").OrderBy(x => x.Action).ToListAsync();
                // One authorized person is enough, and every change names them once, however often it was sent.
                Assert.Equal(["rider.reactivate", "rider.suspend"], audit.Select(x => x.Action));
                Assert.All(audit, x => Assert.Equal((near.Id, rider.Id), (x.ActorId, x.ResourceId)));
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
