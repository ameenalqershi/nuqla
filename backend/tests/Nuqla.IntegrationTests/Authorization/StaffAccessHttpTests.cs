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
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Storage;
using Nuqla.IntegrationTests.Storage;

namespace Nuqla.IntegrationTests.Authorization;

/// <summary>The owner creates staff, who activate their own credentials and then reach
/// exactly their city. No grant row is written by hand.</summary>
public sealed class StaffAccessHttpTests
{
    [PostgresFact]
    public async Task StaffActivateAndReachOnlyTheirOwnCity()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_staff_" + Guid.NewGuid().ToString("N") + "_test";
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
            Nuqla.Api.Support.SupportServiceRegistration.AddSupportRepository(builder.Services);
            builder.Services.RemoveAll<TimeProvider>();
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>();
            var composition = CashCycleComposition.Configure(builder);
            var codes = new CapturedCodes();
            builder.Services.RemoveAll<IOtpSender>();
            builder.Services.AddSingleton<IOtpSender>(codes);
            builder.Services.RemoveAll<IMalwareScanner>();
            builder.Services.AddSingleton<IMalwareScanner>(scanner);
            builder.Services.AddHttpClient("private-storage").ConfigurePrimaryHttpMessageHandler(() => s3);
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
            composition.Map(app);
            Nuqla.Api.Identity.IdentityEndpoints.MapIdentity(app);
            await app.StartAsync();
            string own, other, control;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
                async Task<string> Token(Guid id) => sessions.Create(await db.Set<UserAccount>().SingleAsync(a => a.Id == id)).AccessToken;
                own = await Token(captain.Id); other = await Token(stranger.Id); control = await Token(owner.Id);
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
            var number = "01234567890"; var expires = clock.Now.AddYears(1);
            foreach (var (token, place) in new[] { (own, city), (other, elsewhere) })
                await Ok<Captain>(Send(HttpMethod.Post, "/captains/me/registration", token, new CaptainRegistration("Joining captain", place)));
            var identity = await Upload(S3PrivateStorageTests.Png(1)); var license = await Upload(S3PrivateStorageTests.Png(2));
            await Verify();
            await Ok<Captain>(Send(HttpMethod.Post, "/captains/me/identity", own, new CaptainIdentitySubmission(number, identity, license, expires, expires)));

            var roles = (await Ok<StaffRolePage>(Send(HttpMethod.Get, "/staff/roles", control))).Items;
            Assert.Equal(["المدير العام", "مشرف العمليات", "المحاسب", "موظف الدعم"], roles.Select(r => r.Name));
            var supervisor = roles[1];
            var input = new StaffInput("City reviewer", "Reviewer@example.test", supervisor.Id, city);
            await Refused(403, Send(HttpMethod.Post, "/staff", own, input));
            await Refused(403, Send(HttpMethod.Post, "/staff", control, input with { RoleId = roles[0].Id }));
            await Refused(400, Send(HttpMethod.Post, "/staff", control, input with { CityId = Guid.NewGuid() }));
            var key = Guid.NewGuid().ToString("N");
            var created = await Ok<Staff>(Send(HttpMethod.Post, "/staff", control, input, key: key));
            var code = created.ActivationCode!;
            Assert.Equal(code, (await Ok<Staff>(Send(HttpMethod.Post, "/staff", control, input, key: key))).ActivationCode);
            await Refused(409, Send(HttpMethod.Post, "/staff", control, input));
            await using (var db = Context())
                Assert.DoesNotContain(await db.IdempotencyRecords.Select(r => r.ResponseJson).ToListAsync(), r => r.Contains(code, StringComparison.Ordinal));
            Assert.All((await Ok<StaffPage>(Send(HttpMethod.Get, "/staff", control))).Items, s => Assert.Null(s.ActivationCode));

            async Task<string> Activate(string email, string activation, string password)
            {
                await Refused(401, Send(HttpMethod.Post, "/auth/admin/activate", "", new StaffActivationRequest(email, "NQ-0000-0000-0000-0000", password)));
                await Refused(400, Send(HttpMethod.Post, "/auth/admin/activate", "", new StaffActivationRequest(email, activation, "short")));
                var first = await Ok<StaffActivation>(Send(HttpMethod.Post, "/auth/admin/activate", "", new StaffActivationRequest(email, activation, password)));
                // A lost reply can be repeated until the first sign-in; only the newest secret works.
                var last = await Ok<StaffActivation>(Send(HttpMethod.Post, "/auth/admin/activate", "", new StaffActivationRequest(email, activation, password)));
                Assert.NotEqual(first.TotpSecret, last.TotpSecret);
                var session = await Ok<Session>(Send(HttpMethod.Post, "/auth/admin", "", new AdminLogin(email, password, IdentityTestHost.Totp(last.TotpSecret, clock.Now))));
                await Refused(401, Send(HttpMethod.Post, "/auth/admin/activate", "", new StaffActivationRequest(email, activation, password)));
                return session.AccessToken;
            }
            var staff = await Activate("reviewer@example.test", code, "a long staff password");

            // The default supervisor does not manage users until the owner allows it.
            await Refused(403, Send(HttpMethod.Get, "/captains", staff));
            string[] review = ["cap-01.listCaptains", "cap-01.getCaptainById", "cap-01.listCaptainDocuments", "cap-01.reviewDocument",
                "cap-01.reviewCaptain", "cap-02.reviewVehicle", "eng-02.getAttachmentAccess", "id-02.listStaffRoles", "id-02.updateStaffRole",
                "id-02.createStaff", "id-02.updateStaff"];
            var wider = new StaffRoleInput(supervisor.Name, [.. supervisor.Permissions, .. review]);
            await Refused(400, Send(HttpMethod.Put, $"/staff/roles/{supervisor.Id}", control, wider with { Permissions = ["made.up"] }, 1));
            await Refused(412, Send(HttpMethod.Put, $"/staff/roles/{supervisor.Id}", control, wider, 2));
            Assert.Equal(2, (await Ok<StaffRole>(Send(HttpMethod.Put, $"/staff/roles/{supervisor.Id}", control, wider, 1))).Version);
            // The colleague's open app hears of it at once.
            await using (var db = Context())
            {
                var told = Assert.Single(await db.Set<Nuqla.Domain.Support.RecipientNotice>().AsNoTracking().Where(n => n.Kind == "access").ToListAsync());
                Assert.Equal(created.Id, told.RecipientId);
            }
            await Refused(403, Send(HttpMethod.Put, $"/staff/roles/{roles[0].Id}", control, wider, 1));
            await Refused(403, Send(HttpMethod.Put, $"/staff/roles/{supervisor.Id}", staff, wider, 2));
            await Refused(403, Send(HttpMethod.Put, $"/staff/roles/{roles[3].Id}", staff, wider, 1));
            await Refused(403, Send(HttpMethod.Put, $"/staff/{created.Id}", staff, input, created.Version));
            await Refused(403, Send(HttpMethod.Post, "/staff", staff, input with { Email = "other@example.test", CityId = elsewhere }));
            await Refused(403, Send(HttpMethod.Post, "/staff", staff, input with { Email = "other@example.test", RoleId = roles[2].Id }));

            // The same captain is reachable, one from another city is not, and no grant exists.
            Assert.Equal(captain.Id, Assert.Single((await Ok<CaptainPage>(Send(HttpMethod.Get, "/captains", staff))).Items).Id);
            Assert.Equal(2, (await Ok<CaptainPage>(Send(HttpMethod.Get, "/captains", control))).Items.Count);
            Assert.Equal(number, (await Ok<CaptainAdminSummary>(Send(HttpMethod.Get, $"/captains/{captain.Id}", staff))).NationalNumber);
            await Refused(403, Send(HttpMethod.Get, $"/captains/{stranger.Id}", staff));
            foreach (var document in (await Ok<DocumentPage>(Send(HttpMethod.Get, $"/captains/{captain.Id}/documents", staff))).Items)
            {
                await Ok<AttachmentAccess>(Send(HttpMethod.Get, $"/attachments/{document.File!.Id}/access", staff));
                await Ok<Document>(Send(HttpMethod.Post, $"/documents/{document.Id}/decision", staff, new DocumentDecision("approve"), document.Version));
            }
            var summary = (await Ok<CaptainAdminSummary>(Send(HttpMethod.Get, $"/captains/{captain.Id}", staff))).Captain;
            Assert.Equal("approved", (await Ok<Captain>(Send(HttpMethod.Post, $"/captains/{captain.Id}/decision", staff, new Decision("approve"), summary.Version))).Status);

            // The counts cover the same captains the owner can list, and city staff need the permission.
            await Refused(403, Send(HttpMethod.Get, "/captains/summary", staff));
            await Refused(403, Send(HttpMethod.Get, "/vehicles/summary", own));
            var fleet = await Ok<FleetManagementSummary>(Send(HttpMethod.Get, "/captains/summary", control));
            Assert.Equal((0, 1, 0, 0, null), (fleet.AvailableCaptains, fleet.PendingCaptains, fleet.SuspendedCaptains, fleet.ExpiredDocumentVehicles, fleet.AverageRating));
            var cars = await Ok<VehicleFleetSummary>(Send(HttpMethod.Get, "/vehicles/summary", control));
            Assert.Equal((category.Id, 0, 0), (Assert.Single(cars.Categories).CategoryId, cars.Categories[0].VehicleCount, cars.ExpiredDocumentVehicles));

            // Suspension needs its own permission, a known reason and the reviewed version; it signs the captain out.
            var suspend = new AccountAction("suspend", "misconduct", clock.Now.AddDays(1), "شكوى موثقة");
            async Task<long> Version() => (await Ok<CaptainAdminSummary>(Send(HttpMethod.Get, $"/captains/{captain.Id}", control))).Captain.Version;
            async Task<HttpResponseMessage> SignIn()
            {
                var challenge = await Ok<OtpChallenge>(Send(HttpMethod.Post, "/auth/otp", "", new OtpRequest(captain.Phone, "signIn", "captain")));
                return await Send(HttpMethod.Post, "/auth/otp/verify", "", new OtpVerify(challenge.ChallengeId, codes.Last));
            }
            var account = $"/captains/{captain.Id}/account-actions"; var current = await Version();
            await Refused(403, Send(HttpMethod.Post, account, staff, suspend, current));
            await Refused(400, Send(HttpMethod.Post, account, control, suspend with { ReasonCode = "unknown" }, current));
            await Refused(400, Send(HttpMethod.Post, account, control, suspend with { Until = clock.Now }, current));
            await Refused(412, Send(HttpMethod.Post, account, control, suspend, current + 1));
            await Refused(409, Send(HttpMethod.Post, account, control, new AccountAction("reactivate", "review_completed"), current));
            await Ok<Captain>(Send(HttpMethod.Get, "/captains/me", own));
            // A supervisor sees the figures of their own city only; a captain sees none.
            var filter = new ReportFilter(clock.Now.AddDays(-30), clock.Now);
            var board = await Ok<OperationsDashboard>(Send(HttpMethod.Get, "/dashboard", staff));
            Assert.Equal((city, "صنعاء", 0, 0), (board.CityId, board.CityName, board.TodayTrips, board.PendingCaptainReviews));
            Assert.Equal((0, 0), (board.TripChangeBasisPoints, board.RevenueChangeBasisPoints));
            Assert.Equal(7, board.Daily.Count);
            Assert.Equal(0, (await Ok<TripReportSummary>(Send(HttpMethod.Post, "/reports/trips/summary", staff, filter))).TotalTrips);
            Assert.Equal(0, (await Ok<RevenueReportSummary>(Send(HttpMethod.Post, "/reports/revenue/summary", staff, filter with { CityId = city }))).GrossRevenue.MinorUnits);
            await Ok<CaptainReportSummary>(Send(HttpMethod.Post, "/reports/captains/summary", control, filter with { CityId = elsewhere }));
            await Ok<RiderReportSummary>(Send(HttpMethod.Post, "/reports/riders/summary", control, filter));
            await Ok<PaymentReportSummary>(Send(HttpMethod.Post, "/reports/payments/summary", control, filter));
            await Ok<AnalyticsSummary>(Send(HttpMethod.Get, "/dashboard/analytics", staff));
            await Refused(403, Send(HttpMethod.Post, "/reports/trips/summary", staff, filter with { CityId = elsewhere }));
            await Refused(403, Send(HttpMethod.Get, "/dashboard/analytics?cityId=" + elsewhere, staff));
            await Refused(403, Send(HttpMethod.Post, "/reports/trips/summary", control, filter with { CityId = Guid.NewGuid() }));
            await Refused(400, Send(HttpMethod.Post, "/reports/trips/summary", control, filter with { From = clock.Now.AddDays(-200) }));
            await Refused(403, Send(HttpMethod.Get, "/dashboard", own));
            var command = Guid.NewGuid().ToString("N");
            for (var attempt = 0; attempt < 2; attempt++)
                Assert.Equal("suspended", (await Ok<Captain>(Send(HttpMethod.Post, account, control, suspend, current, command))).Status);
            await Refused(401, Send(HttpMethod.Get, "/captains/me", own));
            // Signed out, they cannot read the support number any other way: the refusal gives the one in force.
            async Task<string?> Suspended()
            {
                using var response = await SignIn();
                Assert.Equal(403, (int)response.StatusCode);
                clock.Now = clock.Now.AddSeconds(61);
                using var problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return problem.RootElement.GetProperty("title").GetString();
            }
            async Task Number(long version, string value)
            { await using var db = Context(); db.Add(new Nuqla.Domain.Administration.SettingRevision("support.phone", version, value, owner.Id, clock.Now)); await db.SaveChangesAsync(); }
            Assert.Equal("حسابك موقوف. تواصل مع الدعم على الرقم \u2066+9671000000\u2069", await Suspended());
            await Number(2, "+967770000001");
            Assert.Equal("حسابك موقوف. تواصل مع الدعم على الرقم \u2066+967770000001\u2069", await Suspended());
            await Number(3, "");
            Assert.Equal("حسابك موقوف. تواصل مع الدعم", await Suspended());
            Assert.Equal(captain.Id, Assert.Single((await Ok<CaptainPage>(Send(HttpMethod.Get, "/captains?status=suspended", control))).Items).Id);
            Assert.Equal("approved", (await Ok<Captain>(Send(HttpMethod.Post, account, control, new AccountAction("reactivate", "review_completed"), await Version()))).Status);
            // A temporary suspension ends by itself at the next sign-in, not before.
            await Ok<Captain>(Send(HttpMethod.Post, account, control, suspend with { Until = clock.Now.AddMinutes(6) }, await Version()));
            clock.Now = clock.Now.AddMinutes(3);
            await Refused(403, SignIn());
            clock.Now = clock.Now.AddMinutes(4);
            own = (await Ok<Session>(SignIn())).AccessToken;
            Assert.Equal("approved", (await Ok<Captain>(Send(HttpMethod.Get, "/captains/me", own))).Status);
            await using (var db = Context())
            {
                Assert.Contains(await db.Set<AuditEntry>().Where(a => a.Action == "captain.suspend").Select(a => a.After!).ToListAsync(), a => a.Contains("شكوى موثقة", StringComparison.Ordinal));
                // One authorized person is enough; each change names them once, though the first was sent twice.
                var changes = await db.Set<AuditEntry>().Where(a => a.ActorId == owner.Id && (a.Action == "captain.suspend" || a.Action == "captain.reactivate")).ToListAsync();
                Assert.Equal(["captain.reactivate", "captain.suspend", "captain.suspend"], changes.Select(a => a.Action).Order(StringComparer.Ordinal));
                Assert.All(changes, a => Assert.Equal(captain.Id, a.ResourceId));
                Assert.Empty(await db.Set<ResourceGrant>().ToListAsync());
                // An exact revocation overrides the city scope.
                var revoked = new ResourceGrant(created.Id, "cap-01.getCaptainById", "captain", captain.Id, owner.Id, clock.Now);
                revoked.Revoke(owner.Id, 1, clock.Now);
                db.Add(revoked); await db.SaveChangesAsync();
            }
            await Refused(403, Send(HttpMethod.Get, $"/captains/{captain.Id}", staff));

            // Moving city moves the scope at once; a reset ends the session and the old credentials.
            clock.Now = clock.Now.AddSeconds(1);
            var moved = await Ok<Staff>(Send(HttpMethod.Put, $"/staff/{created.Id}", control, input with { CityId = elsewhere }, created.Version));
            Assert.Equal(stranger.Id, Assert.Single((await Ok<CaptainPage>(Send(HttpMethod.Get, "/captains", staff))).Items).Id);
            clock.Now = clock.Now.AddSeconds(1);
            var reset = await Ok<Staff>(Send(HttpMethod.Put, $"/staff/{created.Id}", control, input with { CityId = elsewhere, ResetAccess = true }, moved.Version));
            await Refused(401, Send(HttpMethod.Get, "/captains", staff));
            Assert.NotEqual(code, reset.ActivationCode);
            clock.Now = clock.Now.AddMinutes(2);
            staff = await Activate("reviewer@example.test", reset.ActivationCode!, "another staff password");
            // The log is newest first, names people, and is closed to city staff.
            await Refused(403, Send(HttpMethod.Get, "/audit", staff));
            var first = await Ok<AuditEventPage>(Send(HttpMethod.Get, "/audit?limit=2", control));
            Assert.Equal(["staff.resetAccess", "staff.update"], first.Items.Select(i => i.Action));
            Assert.All(first.Items, i => Assert.Equal("Owner", i.ActorDisplayName));
            var rest = await Ok<AuditEventPage>(Send(HttpMethod.Get, "/audit?limit=100&cursor=" + first.NextCursor, control));
            Assert.Empty(rest.Items.Select(i => i.Id).Intersect(first.Items.Select(i => i.Id)));
            var approval = Assert.Single(rest.Items, i => i.Action == "captain.approve");
            Assert.Equal((captain.Id, "City reviewer"), (approval.ResourceId, approval.ActorDisplayName));
            Assert.Equal(2, rest.Items.Count(i => i.Action == "document.approve"));
            var role = await Ok<AuditDetail>(Send(HttpMethod.Get, "/audit/" + rest.Items.Single(i => i.Action == "role.update").Id, control));
            Assert.Contains("cap-01.reviewCaptain", role.NewValue); Assert.DoesNotContain("cap-01.reviewCaptain", role.PreviousValue);
            // Search and filters narrow the same newest-first list, page by page.
            async Task<AuditEventPage> Audit(string q) => await Ok<AuditEventPage>(Send(HttpMethod.Get, "/audit?limit=100&" + q, control));
            Assert.Equal(["captain.approve", "captain.reactivate", "captain.suspend", "captain.suspend"],
                (await Audit("kinds=captain")).Items.Select(i => i.Action).Order(StringComparer.Ordinal));
            Assert.All((await Audit("kinds=captain,document")).Items, i => Assert.Matches("^(captain|document)\\.", i.Action));
            Assert.All((await Audit("query=city%20REV")).Items, i => Assert.Equal("City reviewer", i.ActorDisplayName));
            Assert.Equal(3, (await Audit("query=city%20REV")).Items.Count);
            Assert.Equal("role.update", Assert.Single((await Audit("query=" + Uri.EscapeDataString("صلاحيات") + "&queryActions=role.update")).Items).Action);
            Assert.Empty((await Audit("query=" + Uri.EscapeDataString("صلاحيات"))).Items);
            Assert.Equal(approval.Id, Assert.Single((await Audit("query=" + approval.Id.ToString("N")[..8])).Items).Id);
            Assert.Contains((await Audit("query=reactivate")).Items, i => i.Action == "captain.reactivate");
            Assert.Empty((await Audit("from=" + Uri.EscapeDataString(clock.Now.AddMinutes(1).ToString("O")))).Items);
            Assert.Equal(first.Items.Select(i => i.Id), (await Audit("from=" + Uri.EscapeDataString(clock.Now.AddMinutes(-3).ToString("O")))).Items.Select(i => i.Id));
            var staffOnly = await Ok<AuditEventPage>(Send(HttpMethod.Get, "/audit?limit=1&kinds=staff", control));
            var staffNext = await Ok<AuditEventPage>(Send(HttpMethod.Get, "/audit?limit=100&kinds=staff&cursor=" + staffOnly.NextCursor, control));
            Assert.Equal(3, staffOnly.Items.Concat(staffNext.Items).Select(i => i.Id).Distinct().Count());
            Assert.All(staffNext.Items, i => Assert.StartsWith("staff.", i.Action, StringComparison.Ordinal));
            await Refused(400, Send(HttpMethod.Get, "/audit?kinds=captain.approve", control));
            await Refused(400, Send(HttpMethod.Get, "/audit?kinds=" + Uri.EscapeDataString("x;drop"), control));
            await Refused(400, Send(HttpMethod.Get, "/audit?query=" + new string('a', 81), control));
            await Refused(400, Send(HttpMethod.Get, "/audit?from=" + Uri.EscapeDataString(clock.Now.ToString("O")) + "&to=" + Uri.EscapeDataString(clock.Now.AddDays(-1).ToString("O")), control));
            await Refused(404, Send(HttpMethod.Get, "/audit/" + Guid.NewGuid(), control));
            var off = await Ok<Staff>(Send(HttpMethod.Put, $"/staff/{created.Id}", control, input with { CityId = elsewhere, Active = false }, reset.Version));
            Assert.False(off.Active);
            await Refused(401, Send(HttpMethod.Get, "/captains", staff));
            await using (var db = Context())
            {
                Assert.Equal(["captain.approve", "captain.reactivate", "captain.suspend", "captain.suspend", "document.approve", "document.approve", "role.update", "staff.create", "staff.resetAccess", "staff.update", "staff.update"],
                    (await db.Set<AuditEntry>().Select(a => a.Action).ToListAsync()).Order(StringComparer.Ordinal));
                var tamper = await Assert.ThrowsAsync<PostgresException>(() =>
                    db.Database.ExecuteSqlRawAsync("UPDATE \"authorization\".audit_entries SET \"Action\"='x'"));
                Assert.Equal(PostgresErrorCodes.CheckViolation, tamper.SqlState);
                await StaffProvisioning.EnsureAsync(db, await db.Set<UserAccount>().SingleAsync(a => a.Id == owner.Id), "owner@example.test",
                    Nuqla.Api.Http.OperationAuthorization.AllControlPermissions(), clock.Now, default);
                await db.SaveChangesAsync();
                Assert.Equal(4, await db.Set<StaffRoleRecord>().CountAsync());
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

    private sealed class CapturedCodes : IOtpSender
    {
        public string Last { get; private set; } = "";
        public Task SendAsync(Guid challengeId, string phone, string code, DateTimeOffset expiresAt, CancellationToken ct)
        { Last = code; return Task.CompletedTask; }
    }
}
