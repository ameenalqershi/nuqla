using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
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
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Identity;
using Nuqla.Api.Support;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Storage;
using Nuqla.IntegrationTests.Storage;

namespace Nuqla.IntegrationTests.Support;

/// <summary>A rider or captain writes, only the support staff of the right city see it,
/// and one of them takes it, answers and closes it.</summary>
public sealed class LiveSupportHttpTests
{
    [PostgresFact]
    public async Task TicketsReachTheRightStaffAndGetAnswered()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_support_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero) };
        var captain = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "captain", clock.Now);
        var stranger = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "captain", clock.Now);
        var owner = new UserAccount(Guid.NewGuid(), "admin:owner", "control", clock.Now);
        owner.UpdateProfile("Owner", "owner@example.test", null);
        var category = new Nuqla.Domain.Fleet.FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var elsewhere = Guid.NewGuid();
        UserAccount Person(string role, string name) { var a = new UserAccount(Guid.NewGuid(), role == "control" ? "admin:" + name : IdentityTestHost.Phone(), role, clock.Now); a.UpdateProfile(name, null, null); return a; }
        var rider = Person("rider", "Huda"); var agent = Person("control", "Agent"); var far = Person("control", "Far");
        Guid zone = Guid.NewGuid(), tripId = Guid.NewGuid();
        var s3 = new MemoryS3(); var scanner = new StubScanner();
        using var objects = new HttpClient(s3);
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(captain, stranger, category, owner);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", Nuqla.Api.Http.OperationAuthorization.AllControlPermissions(), clock.Now, default);
                await db.SaveChangesAsync();
                var support = await db.Set<StaffRoleRecord>().SingleAsync(r => r.Name == "موظف الدعم");
                foreach (var (member, place) in new[] { (agent, (Guid?)global::RouteRegistrationTests.TestCity), (far, elsewhere) })
                {
                    member.SetPermissions([.. support.Permissions]);
                    db.AddRange(member, new StaffAssignment(member.Id, support.Id, place, member.FullName + "@example.test", owner.Id, clock.Now));
                }
                db.AddRange(rider, new Nuqla.Domain.CaptainOnboarding.CaptainRegistrationRecord(captain.Id, global::RouteRegistrationTests.TestCity, clock.Now),
                    new Nuqla.Domain.CaptainOnboarding.CaptainRegistrationRecord(stranger.Id, elsewhere, clock.Now));
                await using var tx = await db.Database.BeginTransactionAsync();
                new Nuqla.Infrastructure.Geography.ZoneRepository(db).Add(new Nuqla.Domain.Geography.ServiceZone(zone, elsewhere, "Aden",
                    [new(12, 44), new(13, 44), new(13, 45)], true, 10_000));
                await db.SaveChangesAsync();
                var tariff = new FareTariff(Guid.NewGuid(), zone, category.Id, 1, 100, 200, 60, 0, 30, 10000, 1250, clock.Now, true);
                var quote = FareCalculator.Issue(rider.Id, Guid.NewGuid(), Guid.NewGuid(), zone, category.Id, 4, 1500, 90, false, tariff, clock.Now, TimeSpan.FromMinutes(5));
                quote.BindRouteEvidence(new(zone, 1, 10000, zone, 1, 10000, category.Version, 12.4, 44.2, 12.5, 44.3, clock.Now));
                var presentation = new FareQuotePresentation(quote, new(new(quote.PickupId, "Pickup", "Pickup", 12.4, 44.2),
                    new(quote.DestinationId, "Destination", "Destination", 12.5, 44.3), category.Name, 45, 60));
                quote.MarkConsumed(tripId, clock.Now.AddSeconds(1));
                db.AddRange(tariff, quote, presentation, TripLifecycle.CreateSearching(tripId, rider.Id, InitialCashPolicy.MethodId, quote));
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            var settings = global::RouteRegistrationTests.QualificationSettings();
            settings["ConnectionStrings:Nuqla"] = cs.ConnectionString;
            global::RouteRegistrationTests.EnableDocuments(settings);
            global::RouteRegistrationTests.EnableJoining(settings);
            settings["Identity:OtpHashKey"] = new string('k', 40);
            settings["CashCycle:Cities:1:Id"] = elsewhere.ToString();
            settings["CashCycle:Cities:1:Name"] = "عدن";
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddNuqla();
            builder.Services.AddFleetCatalog();
            builder.Services.AddSupportRepository().AddSupportInbox();
            builder.Services.RemoveAll<TimeProvider>();
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>();
            var composition = CashCycleComposition.Configure(builder);
            builder.Services.RemoveAll<IMalwareScanner>();
            builder.Services.AddSingleton<IMalwareScanner>(scanner);
            builder.Services.AddHttpClient("private-storage").ConfigurePrimaryHttpMessageHandler(() => s3);
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
            composition.Map(app);
            app.MapSupportOperations("listNotifications", "readNotification");
            await app.StartAsync();
            string own, other, control, ask, desk, away;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
                async Task<string> Token(Guid id) => sessions.Create(await db.Set<UserAccount>().SingleAsync(a => a.Id == id)).AccessToken;
                own = await Token(captain.Id); other = await Token(stranger.Id); control = await Token(owner.Id);
                ask = await Token(rider.Id); desk = await Token(agent.Id); away = await Token(far.Id);
                await db.SaveChangesAsync();
            }
            using var client = app.GetTestClient();
            var wire = WireValidator.FromEmbeddedContract();
            async Task<HttpResponseMessage> Send(HttpMethod method, string path, string token, object? body = null, long? version = null, string? key = null)
            {
                using var request = new HttpRequestMessage(method, "/api/v1" + path);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (token.Length == 0) request.Headers.Authorization = null;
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
            async Task Verify()
            {
                await using var scope = app.Services.CreateAsyncScope();
                foreach (var id in await scope.ServiceProvider.GetRequiredService<IAttachmentVerificationQueue>().ReadPendingAsync(null, 10, default))
                    await scope.ServiceProvider.GetRequiredService<AttachmentVerificationConsumer>().ConsumeAsync(id, default);
            }
            FileUploadRequest File(byte[] content, string purpose = "identity", string type = "image/png") =>
                new("document.png", type, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), purpose);
            async Task<Guid> Upload(byte[] content, string purpose = "ticket")
            {
                var ticket = await Ok<UploadTicket>(Send(HttpMethod.Post, "/attachments/uploads", ask, File(content, purpose)));
                using var put = new HttpRequestMessage(HttpMethod.Put, ticket.UploadUrl) { Content = new ByteArrayContent(content) };
                foreach (var header in ticket.RequiredHeaders)
                    if (!put.Headers.TryAddWithoutValidation(header.Name, header.Value)) put.Content.Headers.TryAddWithoutValidation(header.Name, header.Value);
                using var stored = await objects.SendAsync(put);
                stored.EnsureSuccessStatusCode();
                Assert.Equal("verifying", (await Ok<UploadState>(Send(HttpMethod.Post, $"/attachments/uploads/{ticket.UploadId}/complete", ask))).Status);
                return ticket.UploadId;
            }

            static string[] Names(TicketPage page) => page.Items.Select(i => i.Subject).ToArray();
            var photo = await Upload(S3PrivateStorageTests.Png(1));
            await Verify();
            var key = Guid.NewGuid().ToString("N");
            var lost = new TicketInput("Lost bag", "trip", "It is black", null, [photo]);
            await Refused(404, Send(HttpMethod.Post, "/tickets", own, lost));
            var ticket = await Ok<Ticket>(Send(HttpMethod.Post, "/tickets", ask, lost, key: key));
            Assert.Equal(ticket.Id, (await Ok<Ticket>(Send(HttpMethod.Post, "/tickets", ask, lost, key: key))).Id);
            Assert.Equal(("T-" + ticket.Id.ToString("N")[..8].ToUpperInvariant(), "open", "normal"), (ticket.ReferenceNumber, ticket.Status, ticket.Priority));
            await Refused(404, Send(HttpMethod.Post, "/tickets", ask, lost with { TripId = Guid.NewGuid(), AttachmentIds = null }));
            clock.Now = clock.Now.AddSeconds(1);
            var trip = await Ok<Ticket>(Send(HttpMethod.Post, "/tickets", ask, new TicketInput("Aden trip", "trip", "Wrong way", tripId)));
            Assert.Equal("NU-" + tripId.ToString("N"), trip.TripReference);
            clock.Now = clock.Now.AddSeconds(1);
            var danger = await Ok<Ticket>(Send(HttpMethod.Post, "/tickets", own, new TicketInput("Danger", "safety", "Help")));
            clock.Now = clock.Now.AddSeconds(1);
            await Ok<Ticket>(Send(HttpMethod.Post, "/tickets", other, new TicketInput("Aden captain", "payment", "Fee")));

            // Only the safety ticket interrupts people, and only those whose queue shows it.
            await using (var db = Context())
            {
                var alerts = await db.Set<Nuqla.Domain.Support.RecipientNotice>().AsNoTracking().Where(n => n.Title == "تذكرة دعم عاجلة").ToListAsync();
                Assert.Equal(new[] { agent.Id, owner.Id }.Order(), alerts.Select(n => n.RecipientId).Order());
                Assert.All(alerts, n => { Assert.Equal(danger.Id, n.ResourceId); Assert.DoesNotContain("Help", n.Body); });
            }

            // Own tickets are newest first; staff see safety first, then whoever waited longest.
            Assert.Equal(["Aden trip", "Lost bag"], Names(await Ok<TicketPage>(Send(HttpMethod.Get, "/tickets", ask))));
            Assert.Equal(["Danger", "Lost bag"], Names(await Ok<TicketPage>(Send(HttpMethod.Get, "/tickets", desk))));
            Assert.Equal(["Lost bag", "Aden trip", "Aden captain"], Names(await Ok<TicketPage>(Send(HttpMethod.Get, "/tickets", away))));
            var first = await Ok<TicketPage>(Send(HttpMethod.Get, "/tickets?limit=2", control));
            Assert.Equal(["Danger", "Lost bag"], Names(first));
            Assert.Equal(["Aden trip", "Aden captain"], Names(await Ok<TicketPage>(Send(HttpMethod.Get, "/tickets?limit=2&cursor=" + first.NextCursor, control))));
            await Refused(404, Send(HttpMethod.Get, "/tickets/" + danger.Id, away));
            await Refused(404, Send(HttpMethod.Get, "/tickets/" + danger.Id, ask));
            await Refused(404, Send(HttpMethod.Get, "/tickets/" + trip.Id, desk));

            var seen = await Ok<Ticket>(Send(HttpMethod.Get, "/tickets/" + ticket.Id, desk));
            Assert.Equal(("Huda", (string?)null), (seen.RequesterDisplayName, seen.AssignedStaffName));
            Assert.Equal(photo, Assert.Single(seen.Messages[0].Attachments!).Id);
            await Ok<AttachmentAccess>(Send(HttpMethod.Get, $"/attachments/{photo}/access", desk));
            await Ok<AttachmentAccess>(Send(HttpMethod.Get, $"/attachments/{photo}/access", ask));
            await Refused(404, Send(HttpMethod.Get, $"/attachments/{photo}/access", own));

            // The far agent cannot be given a captain's ticket from this city, nor can a captain answer as staff.
            await Refused(403, Send(HttpMethod.Put, "/tickets/" + danger.Id, desk, new TicketUpdate("inProgress", far.Id), danger.Version));
            await Refused(403, Send(HttpMethod.Put, "/tickets/" + danger.Id, own, new TicketUpdate("inProgress", agent.Id), danger.Version));
            var taken = await Ok<Ticket>(Send(HttpMethod.Put, "/tickets/" + ticket.Id, desk, new TicketUpdate("inProgress", agent.Id, "We found it"), seen.Version));
            Assert.Equal("Agent", taken.AssignedStaffName);
            await Refused(412, Send(HttpMethod.Put, "/tickets/" + ticket.Id, desk, new TicketUpdate("inProgress", agent.Id, "Again"), seen.Version));
            var answered = await Ok<Ticket>(Send(HttpMethod.Get, "/tickets/" + ticket.Id, ask));
            Assert.Equal("We found it", answered.Messages[^1].Body); Assert.Null(answered.AssignedStaffName);
            await Ok<TicketMessage>(Send(HttpMethod.Post, $"/tickets/{ticket.Id}/messages", ask, new MessageInput("Thank you")));
            var latest = await Ok<Ticket>(Send(HttpMethod.Get, "/tickets/" + ticket.Id, desk));
            var closed = await Ok<Ticket>(Send(HttpMethod.Put, "/tickets/" + ticket.Id, desk, new TicketUpdate("closed", agent.Id, "Done"), latest.Version));
            Assert.Equal("closed", closed.Status);
            await Refused(409, Send(HttpMethod.Post, $"/tickets/{ticket.Id}/messages", ask, new MessageInput("One more")));
            Assert.Equal(["Danger", "Lost bag"], Names(await Ok<TicketPage>(Send(HttpMethod.Get, "/tickets", desk))));
            Assert.Equal(["Lost bag"], Names(await Ok<TicketPage>(Send(HttpMethod.Get, "/tickets?status=closed", desk))));
            await Refused(400, Send(HttpMethod.Get, "/tickets?status=lost", desk));
            Assert.Equal(1, (await Ok<SupportSummary>(Send(HttpMethod.Get, "/tickets/summary", desk))).ClosedThisWeek);
            Assert.Equal("+9671000000", (await Ok<SupportContact>(Send(HttpMethod.Get, "/support/contact", ask))).Phone);
            Assert.Equal(2, (await Ok<NoticePage>(Send(HttpMethod.Get, "/notifications", ask))).Items.Count);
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
