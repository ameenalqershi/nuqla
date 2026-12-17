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
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Storage;
using Nuqla.IntegrationTests.Storage;

namespace Nuqla.IntegrationTests.CaptainOnboarding;

/// <summary>A new captain joins over HTTP and ends up online: registration, identity,
/// vehicle, review and duty, on migrated PostgreSQL.</summary>
public sealed class CaptainJoiningHttpTests
{
    [PostgresFact]
    public async Task NewCaptainRegistersIsReviewedAndGoesOnline()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_joining_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero) };
        var captain = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "captain", clock.Now);
        var stranger = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "captain", clock.Now);
        string[] operations = ["cap-01.reviewDocument", "cap-01.reviewCaptain", "cap-01.getCaptainById",
            "cap-01.listCaptainDocuments", "eng-02.getAttachmentAccess", "cap-02.reviewVehicle", "cap-01.listCaptains"];
        var reviewer = new UserAccount(Guid.NewGuid(), "admin:reviewer", "control", clock.Now);
        reviewer.SetPermissions(operations);
        var granter = new UserAccount(Guid.NewGuid(), "admin:granter", "control", clock.Now);
        var category = new Nuqla.Domain.Fleet.FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var s3 = new MemoryS3(); var scanner = new StubScanner();
        using var objects = new HttpClient(s3);
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(captain, stranger, reviewer, granter, category);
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
            builder.Services.RemoveAll<IMalwareScanner>();
            builder.Services.AddSingleton<IMalwareScanner>(scanner);
            builder.Services.AddHttpClient("private-storage").ConfigurePrimaryHttpMessageHandler(() => s3);
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
            composition.Map(app);
            await app.StartAsync();
            string own, other, control;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
                async Task<string> Token(Guid id) => sessions.Create(await db.Set<UserAccount>().SingleAsync(a => a.Id == id)).AccessToken;
                own = await Token(captain.Id); other = await Token(stranger.Id); control = await Token(reviewer.Id);
                await db.SaveChangesAsync();
            }
            using var client = app.GetTestClient();
            var wire = WireValidator.FromEmbeddedContract();
            async Task<HttpResponseMessage> Send(HttpMethod method, string path, string token, object? body = null, long? version = null, string? key = null)
            {
                using var request = new HttpRequestMessage(method, "/api/v1" + path);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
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
            async Task<Guid> Upload(byte[] content, string purpose = "identity")
            {
                var ticket = await Ok<UploadTicket>(Send(HttpMethod.Post, "/captains/me/documents/upload", own, File(content, purpose)));
                using var put = new HttpRequestMessage(HttpMethod.Put, ticket.UploadUrl) { Content = new ByteArrayContent(content) };
                foreach (var header in ticket.RequiredHeaders)
                    if (!put.Headers.TryAddWithoutValidation(header.Name, header.Value)) put.Content.Headers.TryAddWithoutValidation(header.Name, header.Value);
                using var stored = await objects.SendAsync(put);
                stored.EnsureSuccessStatusCode();
                Assert.Equal("verifying", (await Ok<UploadState>(Send(HttpMethod.Post, $"/captains/me/documents/uploads/{ticket.UploadId}/complete", own))).Status);
                return ticket.UploadId;
            }

            var city = global::RouteRegistrationTests.TestCity;
            Assert.Equal(city, Assert.Single((await Ok<CityPage>(Send(HttpMethod.Get, "/cities", own))).Items).Id);
            await Refused(400, Send(HttpMethod.Post, "/captains/me/registration", own, new CaptainRegistration("New captain", Guid.NewGuid())));
            await Refused(403, Send(HttpMethod.Post, "/captains/me/registration", control, new CaptainRegistration("New captain", city)));
            var expires = clock.Now.AddYears(1);
            var identity = await Upload(S3PrivateStorageTests.Png(1)); var license = await Upload(S3PrivateStorageTests.Png(2));
            await Verify();
            var declared = new CaptainIdentitySubmission("01234567890", identity, license, expires, expires);
            await Refused(409, Send(HttpMethod.Post, "/captains/me/identity", own, declared));
            var joined = await Ok<Captain>(Send(HttpMethod.Post, "/captains/me/registration", own, new CaptainRegistration(" New captain ", city)));
            Assert.Equal(("New captain", "pending"), (joined.FullName, joined.Status));
            await Refused(400, Send(HttpMethod.Post, "/captains/me/identity", own, declared with { NationalNumber = "0123x567890" }));
            await Refused(404, Send(HttpMethod.Post, "/captains/me/identity", other, declared));
            var key = Guid.NewGuid().ToString("N");
            await Ok<Captain>(Send(HttpMethod.Post, "/captains/me/identity", own, declared, key: key));
            await Ok<Captain>(Send(HttpMethod.Post, "/captains/me/identity", own, declared, key: key));
            await using (var db = Context())
            {
                var record = await db.Set<CaptainRegistrationRecord>().SingleAsync();
                Assert.DoesNotContain(declared.NationalNumber, record.ProtectedNationalNumber + record.NationalNumberFingerprint);
                Assert.Equal(2, await db.Set<DocumentReview>().CountAsync());
            }
            // One national number cannot open a second captain account.
            await Ok<Captain>(Send(HttpMethod.Post, "/captains/me/registration", other, new CaptainRegistration("Second", city)));
            await using (var db = Context())
            {
                var record = await db.Set<CaptainRegistrationRecord>().AsNoTracking().SingleAsync(r => r.CaptainId == captain.Id);
                var copy = await db.Set<CaptainRegistrationRecord>().SingleAsync(r => r.CaptainId == stranger.Id);
                copy.DeclareIdentity(record.ProtectedNationalNumber!, record.NationalNumberFingerprint!, clock.Now);
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            }

            var input = new VehicleInput(category.Id, "Toyota", "Corolla", "12345", "White", 4, 2022);
            await Refused(403, Send(HttpMethod.Put, "/captains/me/vehicle", control, input, 1));
            var vehicle = await Ok<Vehicle>(Send(HttpMethod.Put, "/captains/me/vehicle", own, input, 1));
            await Refused(412, Send(HttpMethod.Put, "/captains/me/vehicle", own, input, 1));
            Assert.Equal("pending", vehicle.Status);
            var paper = await Upload(S3PrivateStorageTests.Png(3), "vehicleDocument");
            await Verify();
            await Ok<Document>(Send(HttpMethod.Post, "/captains/me/documents", own, new DocumentInput("vehicle", paper, expires)));

            var approve = new Decision("approve");
            await Refused(403, Send(HttpMethod.Post, $"/vehicles/{vehicle.Id}/decision", control, approve, vehicle.Version));
            await using (var db = Context())
            {
                foreach (var operation in operations)
                    db.Add(new ResourceGrant(reviewer.Id, operation, "captain", captain.Id, granter.Id, clock.Now));
                await db.SaveChangesAsync();
            }
            Assert.Single((await Ok<CaptainPage>(Send(HttpMethod.Get, $"/captains?cityId={city}", control))).Items);
            Assert.Empty((await Ok<CaptainPage>(Send(HttpMethod.Get, $"/captains?cityId={Guid.NewGuid()}", control))).Items);
            await Refused(409, Send(HttpMethod.Post, $"/vehicles/{vehicle.Id}/decision", control, approve, vehicle.Version));
            foreach (var document in (await Ok<DocumentPage>(Send(HttpMethod.Get, $"/captains/{captain.Id}/documents", control))).Items)
            {
                await Ok<AttachmentAccess>(Send(HttpMethod.Get, $"/attachments/{document.File!.Id}/access", control));
                await Ok<Document>(Send(HttpMethod.Post, $"/documents/{document.Id}/decision", control, new DocumentDecision("approve"), document.Version));
            }
            await Refused(400, Send(HttpMethod.Post, $"/vehicles/{vehicle.Id}/decision", control, new Decision("reject", "unknown"), vehicle.Version));
            var decisionKey = Guid.NewGuid().ToString("N");
            var reviewed = await Ok<Vehicle>(Send(HttpMethod.Post, $"/vehicles/{vehicle.Id}/decision", control, approve, vehicle.Version, decisionKey));
            Assert.Equal("approved", reviewed.Status);
            Assert.Equal(reviewed, await Ok<Vehicle>(Send(HttpMethod.Post, $"/vehicles/{vehicle.Id}/decision", control, approve, vehicle.Version, decisionKey)));
            var current = (await Ok<CaptainAdminSummary>(Send(HttpMethod.Get, $"/captains/{captain.Id}", control))).Captain;
            Assert.Equal("approved", (await Ok<Captain>(Send(HttpMethod.Post, $"/captains/{captain.Id}/decision", control, approve, current.Version))).Status);
            await Refused(409, Send(HttpMethod.Post, "/captains/me/registration", own, new CaptainRegistration("Renamed", city)));

            var ready = await Ok<Captain>(Send(HttpMethod.Get, "/captains/me", own));
            Assert.Equal("online", (await Ok<Captain>(Send(HttpMethod.Put, "/captains/me/availability", own, new Availability("online"), ready.Version))).Availability);
            await Refused(409, Send(HttpMethod.Put, "/captains/me/vehicle", own, input with { Plate = "999" }, reviewed.Version));
            // The captain's own read tells when the break ends, so the app can show it after a restart.
            var breakUntil = clock.GetUtcNow().AddMinutes(30);
            var working = await Ok<Captain>(Send(HttpMethod.Get, "/captains/me", own));
            Assert.Null(working.BreakUntil);
            await Ok<Captain>(Send(HttpMethod.Put, "/captains/me/availability", own, new Availability("break", BreakUntil: breakUntil, ResumeMode: "automatic"), working.Version));
            var paused = await Ok<Captain>(Send(HttpMethod.Get, "/captains/me", own));
            Assert.Equal(("break", breakUntil, "automatic"), (paused.Availability, paused.BreakUntil!.Value, paused.ResumeMode));
            Assert.Null((await Ok<Captain>(Send(HttpMethod.Put, "/captains/me/availability", own, new Availability("online"), paused.Version))).BreakUntil);
            await using (var db = Context())
            {
                Assert.True((await db.Set<VehicleDecisionRecord>().SingleAsync()).Approved);
                var tamper = await Assert.ThrowsAsync<PostgresException>(() =>
                    db.Database.ExecuteSqlRawAsync("DELETE FROM captain_onboarding.vehicle_decisions"));
                Assert.Equal(PostgresErrorCodes.CheckViolation, tamper.SqlState);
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
