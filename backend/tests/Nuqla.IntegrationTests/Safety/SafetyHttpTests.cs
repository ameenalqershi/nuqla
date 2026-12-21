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
using Nuqla.Infrastructure.Safety;

namespace Nuqla.IntegrationTests.Safety;

/// <summary>Trip sharing and safety reports through the real host: who may share, what a
/// stranger with the link sees, which staff hear about a report, and how it is closed.</summary>
public sealed class SafetyHttpTests
{
    private static readonly string[] Staff = ["saf-01.listIncidents", "saf-01.getIncident", "saf-01.resolveIncident", "saf-01.assignIncident", "saf-01.getSafetySummary"];

    [PostgresFact]
    public async Task SharingAndReportsReachOnlyTheRightPeople()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_safety_" + Guid.NewGuid().ToString("N") + "_test";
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
                db.AddRange(owner, near, far, rider, captain, stranger);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", OperationAuthorization.AllControlPermissions(), clock.Now, default);
                await db.SaveChangesAsync();
                await using (var tx = await new EfUnitOfWork(db).BeginAsync("safety-test", default))
                {
                    new ZoneRepository(db).Add(zone);
                    db.AddRange(tariff, quote, trip);
                    await tx.CommitAsync(default);
                }
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 1)).Id;
                foreach (var (member, city) in new[] { (near, global::RouteRegistrationTests.TestCity), (far, Guid.NewGuid()) })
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
                using var request = new HttpRequestMessage(method, path.StartsWith("/share", StringComparison.Ordinal) && !path.StartsWith("/shared", StringComparison.Ordinal) ? path : "/api/v1" + path);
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
            async Task Change(Action<TripLifecycle> act)
            {
                await using var db = Context();
                act(await db.Set<TripLifecycle>().SingleAsync());
                await db.SaveChangesAsync();
            }
            async Task Locate(double latitude, double longitude, long sequence)
            {
                await using var db = Context();
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TrackingTransaction.LockKey(captain.Id), default);
                await new TrackingRepository(db).StoreLatestAsync(captain.Id, new LocationObservation(new(latitude, longitude), clock.Now, 5, sequence), default);
                await tx.CommitAsync(default);
            }
            async Task<int> Detect()
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<IncidentService>().DetectDeviationsAsync(default);
            }
            async Task<string[]> Notices(UserAccount who)
            {
                await using var db = Context();
                return await db.Set<RecipientNotice>().Where(n => n.RecipientId == who.Id).OrderBy(n => n.CreatedAt).Select(n => n.Title).ToArrayAsync();
            }

            // Sharing starts with a captain and belongs to the people in the trip.
            string share = $"/trips/{tripId}/share";
            string Link(ShareLink link) { Assert.StartsWith("https://api.example.test/share#", link.Url); return "/shared-trip?token=" + link.Url.Split('#')[1]; }
            await Refused(409, Send(HttpMethod.Post, share, rider));
            await Change(t => t.Assign(1, captain.Id, Guid.NewGuid(), clock.Now));
            await Locate(15.35, 44.2, 1);
            await Refused(401, Send(HttpMethod.Post, share, null));
            await Refused(404, Send(HttpMethod.Post, share, stranger));
            await Refused(403, Send(HttpMethod.Post, share, owner));
            var mine = Link(await Ok<ShareLink>(Send(HttpMethod.Post, share, rider)));
            var theirs = Link(await Ok<ShareLink>(Send(HttpMethod.Post, share, captain)));
            var seen = await Ok<SharedTripSnapshot>(Send(HttpMethod.Get, mine, null));
            Assert.Equal(("assigned", 15.35), (seen.Status, seen.Location!.Latitude));
            using (var raw = await Send(HttpMethod.Get, mine, null))
            {
                Assert.True(raw.Headers.CacheControl!.NoStore);
                var text = await raw.Content.ReadAsStringAsync();
                foreach (var secret in new[] { "Rider Name", "Captain Name", "96777", tripId.ToString(), tripId.ToString("N") }) Assert.DoesNotContain(secret, text);
            }
            using (var page = await Send(HttpMethod.Get, "/share", null))
            {
                Assert.Equal("text/html", page.Content.Headers.ContentType!.MediaType);
                Assert.Contains("default-src 'none'", page.Headers.GetValues("Content-Security-Policy").Single());
            }
            await Refused(410, Send(HttpMethod.Get, "/shared-trip?token=" + new string('A', 64), null));
            // A captain cannot end the rider's sharing, only their own.
            Assert.Equal(204, (int)(await Send(HttpMethod.Delete, share, captain)).StatusCode);
            await Refused(410, Send(HttpMethod.Get, theirs, null));
            await Ok<SharedTripSnapshot>(Send(HttpMethod.Get, mine, null));
            var links = new List<string>();
            for (var i = 0; i < 5; i++) { clock.Now = clock.Now.AddSeconds(1); links.Add(Link(await Ok<ShareLink>(Send(HttpMethod.Post, share, rider)))); }
            await Refused(410, Send(HttpMethod.Get, mine, null));
            await Ok<SharedTripSnapshot>(Send(HttpMethod.Get, links[0], null));
            Assert.Equal(204, (int)(await Send(HttpMethod.Delete, share, rider)).StatusCode);
            await Refused(410, Send(HttpMethod.Get, links[^1], null));
            var last = Link(await Ok<ShareLink>(Send(HttpMethod.Post, share, rider)));

            // Asking for help twice keeps one report, with the newest place.
            var help = new IncidentInput("sos", "I need help", tripId, new(15.36, 44.21));
            await Refused(404, Send(HttpMethod.Post, "/incidents", stranger, help));
            await Refused(403, Send(HttpMethod.Post, "/incidents", near, help));
            await Refused(400, Send(HttpMethod.Post, "/incidents", rider, help with { Category = "routeDeviation" }));
            await Refused(400, Send(HttpMethod.Post, "/incidents", rider, help with { Description = " " }));
            var sos = await Ok<Incident>(Send(HttpMethod.Post, "/incidents", rider, help));
            Assert.Equal(("S-1", "open"), (sos.ReferenceNumber, sos.Status));
            Assert.Null(sos.ContactPhone);
            var again = await Ok<Incident>(Send(HttpMethod.Post, "/incidents", rider, help with { Location = new(15.37, 44.22) }));
            Assert.Equal((sos.Id, 2L), (again.Id, again.Version));
            // A place that is not on Earth never replaces the last good one.
            await Refused(400, Send(HttpMethod.Post, "/incidents", rider, help with { Location = new(91, 44.22) }));
            await Refused(400, Send(HttpMethod.Post, "/incidents", rider, help with { Description = "help\0me" }));
            Assert.Equal(["بلاغ طوارئ جديد"], await Notices(near));
            Assert.Equal(["بلاغ طوارئ جديد"], await Notices(owner));
            Assert.Empty(await Notices(far));

            // Only staff of the trip's city read it, with the number to call.
            string report = $"/incidents/{sos.Id}";
            Assert.Empty((await Ok<IncidentPage>(Send(HttpMethod.Get, "/incidents", far))).Items);
            await Refused(403, Send(HttpMethod.Get, report, far));
            await Refused(403, Send(HttpMethod.Get, report, rider));
            Assert.Null(Assert.Single((await Ok<IncidentPage>(Send(HttpMethod.Get, "/incidents?category=sos&status=active", near))).Items).ContactPhone);
            Assert.Empty((await Ok<IncidentPage>(Send(HttpMethod.Get, "/incidents?status=resolved", near))).Items);
            var detail = await Ok<Incident>(Send(HttpMethod.Get, report, near));
            Assert.Equal(("rider", "Rider Name", rider.Phone, 15.37), (detail.ContactRole, detail.ContactName, detail.ContactPhone, detail.Location!.Latitude));
            Assert.Equal(1, (await Ok<SafetySummary>(Send(HttpMethod.Get, "/incidents/summary", near))).ActiveSos);
            Assert.Equal(0, (await Ok<SafetySummary>(Send(HttpMethod.Get, "/incidents/summary", far))).ActiveSos);

            // Work passes between people who can reach the report, and closing needs a reason.
            await Refused(400, Send(HttpMethod.Post, report + "/assignment", near, new IncidentAssignment(far.Id), 2));
            await Refused(412, Send(HttpMethod.Post, report + "/assignment", near, new IncidentAssignment(near.Id), 1));
            var taken = await Ok<Incident>(Send(HttpMethod.Post, report + "/assignment", near, new IncidentAssignment(near.Id), 2));
            Assert.Equal(("investigating", "near"), (taken.Status, taken.AssignedStaffName));
            // A decision refused inside the report leaves the report, its audit trail and the request key as they were,
            // both when the request layer refuses it and when only the report itself can.
            await Refused(400, Send(HttpMethod.Post, report + "/decision", near, new IncidentDecision("resolve", "handled", Notes: "bad\0note"), 3));
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var session = await db.Set<LoginSession>().Where(x => x.ActorId == near.Id).Select(x => x.Id).SingleAsync();
                var fault = await Assert.ThrowsAsync<AppFault>(() => scope.ServiceProvider.GetRequiredService<IncidentService>().DecideAsync(
                    new AuthenticatedActor(near.Id, session, "control", Staff), sos.Id,
                    new IncidentDecision("resolve", "handled", Notes: "bad\0note"), 3, "refused-decision-0001", default));
                Assert.Equal((400, "validation_failed"), (fault.Status, fault.Code));
            }
            await using (var db = Context())
            {
                var kept = await db.Set<Nuqla.Domain.Safety.Incident>().AsNoTracking().SingleAsync(x => x.Id == sos.Id);
                Assert.Equal((Nuqla.Domain.Safety.IncidentStatus.Investigating, 3L, (Guid?)near.Id, (string?)null, (string?)null, 15.37),
                    (kept.Status, kept.Version, kept.AssignedStaffId, kept.DecisionReason, kept.DecisionNotes, kept.Latitude!.Value));
                Assert.Equal(["incident.assign"], await db.Set<AuditEntry>().Where(x => x.ResourceType == "incident").Select(x => x.Action).ToListAsync());
                Assert.False(await db.IdempotencyRecords.AnyAsync(x => x.Key == "refused-decision-0001"));
            }
            await Refused(400, Send(HttpMethod.Post, report + "/decision", near, new IncidentDecision("resolve", "handled"), 3));
            await Refused(400, Send(HttpMethod.Post, report + "/decision", near, new IncidentDecision("resolve", "escalated", Notes: "x"), 3));
            await Refused(400, Send(HttpMethod.Post, report + "/decision", near, new IncidentDecision("escalate", "escalated", near.Id, "Needs a manager"), 3));
            clock.Now = clock.Now.AddSeconds(1);
            var up = await Ok<Incident>(Send(HttpMethod.Post, report + "/decision", near, new IncidentDecision("escalate", "escalated", owner.Id, "Needs a manager"), 3));
            Assert.Equal(("investigating", owner.Id), (up.Status, up.AssignedStaffId!.Value));
            Assert.Equal(["بلاغ طوارئ جديد", "بلاغ أمني مُسند إليك"], await Notices(owner));
            var closed = await Ok<Incident>(Send(HttpMethod.Post, report + "/decision", owner, new IncidentDecision("resolve", "handled", Notes: "Rider is safe"), 4));
            Assert.Equal(("resolved", "Rider is safe"), (closed.Status, closed.DecisionNotes));
            await Refused(409, Send(HttpMethod.Post, report + "/decision", owner, new IncidentDecision("investigate", "under_review"), 5));
            Assert.Equal(["أُغلق بلاغك S-1"], await Notices(rider));

            // The server itself notices a captain who left the road, once per trip.
            await Change(t => { t.MarkArrived(2, captain.Id, clock.Now); t.MarkStarted(3, captain.Id, clock.Now); });
            await Locate(15.37, 44.25, 2);
            Assert.Equal(0, await Detect());
            clock.Now = clock.Now.AddMinutes(10);
            await Locate(15.55, 44.45, 3);
            Assert.Equal(1, await Detect());
            Assert.Equal(0, await Detect());
            var alert = Assert.Single((await Ok<IncidentPage>(Send(HttpMethod.Get, "/incidents?category=routeDeviation", near))).Items);
            Assert.Equal(("rider", rider.Phone), ((await Ok<Incident>(Send(HttpMethod.Get, $"/incidents/{alert.Id}", near))) is var a ? (a.ContactRole, a.ContactPhone) : default));
            Assert.Equal(1, (await Ok<SafetySummary>(Send(HttpMethod.Get, "/incidents/summary", near))).RouteDeviationAlerts);

            // Family sees that the trip ended, then the link dies by itself.
            await Change(t => t.MarkCompleted(4, captain.Id, new(tripId, 4, Guid.NewGuid(), Guid.NewGuid(), 15000, 500, false, clock.Now), tariff, clock.Now));
            var end = await Ok<SharedTripSnapshot>(Send(HttpMethod.Get, last, null));
            Assert.Equal(("completed", null, null), (end.Status, end.Location, end.Destination));
            await Refused(409, Send(HttpMethod.Post, share, rider));
            clock.Now = clock.Now.AddHours(4);
            await Refused(410, Send(HttpMethod.Get, last, null));
            await using (var db = Context())
                Assert.Equal(["incident.assign", "incident.escalate", "incident.resolve"],
                    (await db.Set<AuditEntry>().Where(x => x.ResourceType == "incident").Select(x => x.Action).ToListAsync()).Order(StringComparer.Ordinal));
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
