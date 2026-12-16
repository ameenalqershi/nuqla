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

/// <summary>The whole document journey over HTTP on migrated PostgreSQL, with the real
/// S3 adapter. Only the remote object store and scanner process are replaced.</summary>
public sealed class CaptainDocumentHttpTests
{
    [PostgresFact]
    public async Task CaptainUploadsReviewerOpensThenDecidesAndCaptainIsApproved()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_documents_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero) };
        var captain = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "captain", clock.Now);
        captain.UpdateProfile("Document captain", null, null);
        var stranger = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "captain", clock.Now);
        string[] operations = ["cap-01.reviewDocument", "cap-01.reviewCaptain", "cap-01.getCaptainById",
            "cap-01.listCaptainDocuments", "eng-02.getAttachmentAccess"];
        var reviewer = new UserAccount(Guid.NewGuid(), "admin:reviewer", "control", clock.Now);
        reviewer.SetPermissions(operations);
        var granter = new UserAccount(Guid.NewGuid(), "admin:granter", "control", clock.Now);
        var s3 = new MemoryS3(); var scanner = new StubScanner();
        using var objects = new HttpClient(s3);
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(captain, stranger, reviewer, granter);
                await db.SaveChangesAsync();
            }
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            var settings = global::RouteRegistrationTests.QualificationSettings();
            settings["ConnectionStrings:Nuqla"] = cs.ConnectionString;
            global::RouteRegistrationTests.EnableDocuments(settings);
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddNuqla();
            builder.Services.AddFleetCatalog();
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
                Assert.True(response.Headers.CacheControl?.NoStore);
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
            async Task<Guid> Upload(byte[] content)
            {
                var ticket = await Ok<UploadTicket>(Send(HttpMethod.Post, "/captains/me/documents/upload", own, File(content)));
                using var put = new HttpRequestMessage(HttpMethod.Put, ticket.UploadUrl) { Content = new ByteArrayContent(content) };
                foreach (var header in ticket.RequiredHeaders)
                    if (!put.Headers.TryAddWithoutValidation(header.Name, header.Value)) put.Content.Headers.TryAddWithoutValidation(header.Name, header.Value);
                using var stored = await objects.SendAsync(put);
                stored.EnsureSuccessStatusCode();
                Assert.Equal("verifying", (await Ok<UploadState>(Send(HttpMethod.Post, $"/captains/me/documents/uploads/{ticket.UploadId}/complete", own))).Status);
                return ticket.UploadId;
            }

            await Refused(415, Send(HttpMethod.Post, "/captains/me/documents/upload", own, File(S3PrivateStorageTests.Png(), type: "application/pdf")));
            await Refused(400, Send(HttpMethod.Post, "/captains/me/documents/upload", own, File(S3PrivateStorageTests.Png(), purpose: "ticket")));
            await Refused(403, Send(HttpMethod.Post, "/captains/me/documents/upload", control, File(S3PrivateStorageTests.Png())));
            scanner.Clean = false;
            var infected = await Upload(S3PrivateStorageTests.Png(7));
            await Verify();
            Assert.Equal("rejected", (await Ok<UploadState>(Send(HttpMethod.Get, $"/captains/me/documents/uploads/{infected}", own))).Status);
            scanner.Clean = true;
            var expires = clock.Now.AddYears(1);
            await Refused(404, Send(HttpMethod.Post, "/captains/me/documents", own, new DocumentInput("id", infected, expires)));

            var first = await Upload(S3PrivateStorageTests.Png(1));
            await Refused(404, Send(HttpMethod.Post, "/captains/me/documents", own, new DocumentInput("id", first, expires)));
            await Verify();
            await Refused(404, Send(HttpMethod.Get, $"/captains/me/documents/uploads/{first}", other));
            await Refused(403, Send(HttpMethod.Post, "/captains/me/documents", other, new DocumentInput("id", first, expires)));
            await Refused(400, Send(HttpMethod.Post, "/captains/me/documents", own, new DocumentInput("id", first)));
            await Refused(400, Send(HttpMethod.Post, "/captains/me/documents", own, new DocumentInput("passport", first, expires)));
            // A vehicle kind cannot be satisfied by an identity file.
            await Refused(409, Send(HttpMethod.Post, "/captains/me/documents", own, new DocumentInput("vehicle", first, expires)));
            var submitKey = Guid.NewGuid().ToString("N");
            var document = await Ok<Document>(Send(HttpMethod.Post, "/captains/me/documents", own, new DocumentInput("id", first, expires), key: submitKey));
            Assert.Equal(document.Id, (await Ok<Document>(Send(HttpMethod.Post, "/captains/me/documents", own, new DocumentInput("id", first, expires), key: submitKey))).Id);
            Assert.Equal(("pending", 1L, first), (document.Status, document.Version!.Value, document.File!.Id));

            // Permissions alone are not enough: every operation needs this captain's grant.
            var decide = new DocumentDecision("approve");
            await Refused(403, Send(HttpMethod.Get, $"/attachments/{first}/access", control));
            await Refused(403, Send(HttpMethod.Post, $"/documents/{document.Id}/decision", control, decide, 1));
            await using (var db = Context())
            {
                foreach (var operation in operations)
                    db.Add(new ResourceGrant(reviewer.Id, operation, "captain", captain.Id, granter.Id, clock.Now));
                await db.SaveChangesAsync();
            }
            // Deciding without opening the file is refused in both directions.
            await Refused(409, Send(HttpMethod.Post, $"/documents/{document.Id}/decision", control, decide, 1));
            var refusal = new DocumentDecision("reject", "unclear", "Send a full photo");
            await Refused(409, Send(HttpMethod.Post, $"/documents/{document.Id}/decision", control, refusal, 1));
            var access = await Ok<AttachmentAccess>(Send(HttpMethod.Get, $"/attachments/{first}/access", control));
            Assert.Equal(S3PrivateStorageTests.Png(1), await objects.GetByteArrayAsync(access.Url));
            await Refused(404, Send(HttpMethod.Get, $"/attachments/{infected}/access", control));
            await Refused(404, Send(HttpMethod.Get, $"/attachments/{first}/access", other));
            await Refused(400, Send(HttpMethod.Post, $"/documents/{document.Id}/decision", control, new DocumentDecision("reject", "other"), 1));
            await Refused(400, Send(HttpMethod.Post, $"/documents/{document.Id}/decision", control, new DocumentDecision("approve", "unclear"), 1));
            await Refused(412, Send(HttpMethod.Post, $"/documents/{document.Id}/decision", control, refusal, 2));
            var key = Guid.NewGuid().ToString("N");
            var refused = await Ok<Document>(Send(HttpMethod.Post, $"/documents/{document.Id}/decision", control, refusal, 1, key));
            Assert.Equal(refused, await Ok<Document>(Send(HttpMethod.Post, $"/documents/{document.Id}/decision", control, refusal, 1, key)));
            var shown = Assert.Single((await Ok<DocumentPage>(Send(HttpMethod.Get, "/captains/me/documents", own))).Items);
            Assert.Equal(("rejected", "unclear", "Send a full photo"), (shown.Status, shown.RejectionReason, shown.ReuploadInstructions));
            Assert.Empty((await Ok<DocumentPage>(Send(HttpMethod.Get, "/captains/me/documents", other))).Items);

            clock.Now = clock.Now.AddMinutes(1);
            var second = await Upload(S3PrivateStorageTests.Png(2));
            await Verify();
            var renewed = await Ok<Document>(Send(HttpMethod.Post, "/captains/me/documents", own, new DocumentInput("id", second, expires)));
            // Opening the refused file does not count for its replacement.
            await Refused(409, Send(HttpMethod.Post, $"/documents/{renewed.Id}/decision", control, decide, 1));
            var before = await Ok<CaptainAdminSummary>(Send(HttpMethod.Get, $"/captains/{captain.Id}", control));
            Assert.Equal("pending", before.Captain.Status); Assert.Null(before.AcceptanceBasisPoints); Assert.Null(before.Payable);
            await Refused(409, Send(HttpMethod.Post, $"/captains/{captain.Id}/decision", control, new Decision("approve"), before.Captain.Version));
            await Ok<AttachmentAccess>(Send(HttpMethod.Get, $"/attachments/{second}/access", control));
            Assert.Equal(("approved", 2L), (await Ok<Document>(Send(HttpMethod.Post, $"/documents/{renewed.Id}/decision", control, decide, 1))) is var done ? (done.Status, done.Version!.Value) : default);
            await Refused(412, Send(HttpMethod.Post, $"/captains/{captain.Id}/decision", control, new Decision("approve"), before.Captain.Version));
            await Refused(400, Send(HttpMethod.Post, $"/captains/{captain.Id}/decision", control, new Decision("reject", "unclear"), before.Captain.Version));
            var ready = await Ok<CaptainAdminSummary>(Send(HttpMethod.Get, $"/captains/{captain.Id}", control));
            var captainKey = Guid.NewGuid().ToString("N");
            var approved = await Ok<Captain>(Send(HttpMethod.Post, $"/captains/{captain.Id}/decision", control, new Decision("approve"), ready.Captain.Version, captainKey));
            Assert.Equal("approved", approved.Status);
            Assert.Equal(approved.Version, (await Ok<Captain>(Send(HttpMethod.Post, $"/captains/{captain.Id}/decision", control, new Decision("approve"), ready.Captain.Version, captainKey))).Version);
            await using (var db = Context())
            {
                Assert.Equal(2, await db.Set<DocumentFileView>().CountAsync(v => v.ReviewerId == reviewer.Id));
                var notices = await db.Set<Nuqla.Domain.Support.RecipientNotice>().Where(n => n.RecipientId == captain.Id)
                    .OrderBy(n => n.CreatedAt).ThenBy(n => n.Title).Select(n => n.Title).ToListAsync();
                Assert.Equal(["وثيقة تحتاج إلى تحديث", "تم اعتماد حسابك"], notices);
                Assert.Equal(3, await db.Set<ReviewDecisionRecord>().CountAsync(r => r.ReviewerId == reviewer.Id));
                var tamper = await Assert.ThrowsAsync<PostgresException>(() =>
                    db.Database.ExecuteSqlRawAsync("DELETE FROM captain_onboarding.document_file_views"));
                Assert.Equal(PostgresErrorCodes.CheckViolation, tamper.SqlState);
            }
            s3.Down = true;
            await Upload503();
            async Task Upload503()
            {
                // Signing is local; an outage surfaces at verification, which stays queued.
                var ticket = await Ok<UploadTicket>(Send(HttpMethod.Post, "/captains/me/documents/upload", own, File(S3PrivateStorageTests.Png(3))));
                await Ok<UploadState>(Send(HttpMethod.Post, $"/captains/me/documents/uploads/{ticket.UploadId}/complete", own));
                await Assert.ThrowsAsync<AttachmentStorageUnavailableException>(Verify);
                Assert.Equal("verifying", (await Ok<UploadState>(Send(HttpMethod.Get, $"/captains/me/documents/uploads/{ticket.UploadId}", own))).Status);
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
