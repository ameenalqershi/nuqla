using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Nuqla.Api.Composition;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Nuqla.IntegrationTests.Support;

/// <summary>The real host composition: an operational notice reaches exactly the people that were
/// counted, only inside the sender's city, and only while the sender may still send it.</summary>
public sealed class NoticeAudienceHttpTests
{
    [PostgresFact]
    public async Task ANoticeReachesTheReviewedPeopleOfTheSendersCityOnce()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_notices_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero) };
        var city = global::RouteRegistrationTests.TestCity;
        var elsewhere = Guid.NewGuid();
        UserAccount Control(string name, params string[] permissions)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null);
            account.SetPermissions(permissions);
            return account;
        }
        string[] all = ["eng-02.previewNotification", "eng-02.sendNotification"];
        var owner = Control("owner", all); var sender = Control("sender", all); var reader = Control("reader", "eng-02.listNotifications");
        UserAccount Person(string role) => new(Guid.NewGuid(), IdentityTestHost.Phone(), role, clock.Now);
        var first = Person("captain"); var second = Person("captain"); var far = Person("captain"); var rider = Person("rider");
        var settings = global::RouteRegistrationTests.QualificationSettings();
        global::RouteRegistrationTests.EnableDocuments(settings);
        global::RouteRegistrationTests.EnableJoining(settings);
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, sender, reader, first, second, far, rider);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", all, clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 1)).Id;
                foreach (var member in new[] { sender, reader })
                    db.Add(new StaffAssignment(member.Id, role, city, member.FullName + "@example.test", owner.Id, clock.Now));
                foreach (var (captain, home) in new[] { (first, city), (second, city), (far, elsewhere) })
                    db.Add(new CaptainRegistrationRecord(captain.Id, home, clock.Now));
                await db.SaveChangesAsync();
            }
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            settings["ConnectionStrings:Nuqla"] = cs.ConnectionString;
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddNuqla();
            Nuqla.Api.Fleet.FleetEndpoints.AddFleetCatalog(builder.Services);
            Nuqla.Api.Support.SupportServiceRegistration.AddSupportRepository(builder.Services);
            builder.Services.RemoveAll<TimeProvider>();
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>();
            var composition = CashCycleComposition.Configure(builder);
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
            composition.Map(app);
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
                using var request = new HttpRequestMessage(method, "/api/v1/" + path);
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
            async Task<PublicationDispatchResult> Deliver(Guid id)
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<NoticePublicationDispatcher>().DispatchAsync(id, default);
            }
            async Task<Guid[]> Received()
            {
                await using var db = Context();
                return await db.Set<RecipientNotice>().Where(n => n.Kind == "broadcast").Select(n => n.RecipientId).Order().ToArrayAsync();
            }
            const string preview = "notifications/preview";
            NoticeInput Input(string audience, Guid? where) => new("Road closed", "Use the northern road today", audience, where);

            // A city's staff writes to that city only; every city needs an assignment to all of them.
            await Refused(403, Send(HttpMethod.Post, preview, reader, Input("captains", city)));
            await Refused(403, Send(HttpMethod.Post, preview, sender, Input("captains", elsewhere)));
            await Refused(403, Send(HttpMethod.Post, preview, sender, Input("captains", null)));
            Assert.Equal(3, (await Ok<NoticePreview>(Send(HttpMethod.Post, preview, owner, Input("captains", null)))).RecipientCount);
            Assert.Equal(1, (await Ok<NoticePreview>(Send(HttpMethod.Post, preview, sender, Input("riders", city)))).RecipientCount);
            Assert.Equal(3, (await Ok<NoticePreview>(Send(HttpMethod.Post, preview, sender, Input("staff", city)))).RecipientCount);
            Assert.Equal(6, (await Ok<NoticePreview>(Send(HttpMethod.Post, preview, sender, Input("all", city)))).RecipientCount);

            var reviewed = await Ok<NoticePreview>(Send(HttpMethod.Post, preview, sender, Input("captains", city)));
            Assert.Equal(2, reviewed.RecipientCount);
            await Refused(404, Send(HttpMethod.Post, "notifications", owner, new NoticeConfirmation(reviewed.Id)));
            var key = Guid.NewGuid().ToString("N");
            await Ok<Notice>(Send(HttpMethod.Post, "notifications", sender, new NoticeConfirmation(reviewed.Id), key: key));
            await Ok<Notice>(Send(HttpMethod.Post, "notifications", sender, new NoticeConfirmation(reviewed.Id), key: key));
            Assert.Empty(await Received());
            Assert.Equal(PublicationDispatchResult.Processed, await Deliver(reviewed.Id));
            Assert.Equal(PublicationDispatchResult.AlreadyProcessed, await Deliver(reviewed.Id));
            Assert.Equal(new[] { first.Id, second.Id }.Order(), await Received());
            await using (var db = Context())
                Assert.Equal((sender.Id, "notice", reviewed.Id), await db.Set<AuditEntry>().Where(a => a.Action == "notice.send")
                    .Select(a => new ValueTuple<Guid, string, Guid>(a.ActorId, a.ResourceType, a.ResourceId)).SingleAsync());

            // People who joined after the review were not counted, so it must be reviewed again.
            var stale = await Ok<NoticePreview>(Send(HttpMethod.Post, preview, sender, Input("captains", city)));
            await using (var db = Context())
            {
                var late = Person("captain");
                db.Add(late); await db.SaveChangesAsync();
                db.Add(new CaptainRegistrationRecord(late.Id, city, clock.Now)); await db.SaveChangesAsync();
            }
            await Refused(409, Send(HttpMethod.Post, "notifications", sender, new NoticeConfirmation(stale.Id)));

            // Between sending and delivery the sender lost the permission: nothing goes out.
            var held = await Ok<NoticePreview>(Send(HttpMethod.Post, preview, sender, Input("captains", city)));
            await Ok<Notice>(Send(HttpMethod.Post, "notifications", sender, new NoticeConfirmation(held.Id)));
            await using (var db = Context())
            {
                (await db.Set<UserAccount>().SingleAsync(a => a.Id == sender.Id)).SetPermissions(["eng-02.previewNotification"]);
                await db.SaveChangesAsync();
            }
            Assert.Equal(PublicationDispatchResult.ScopeBlocked, await Deliver(held.Id));
            Assert.Equal(2, (await Received()).Length);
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
