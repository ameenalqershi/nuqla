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
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Places;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Profiles;

namespace Nuqla.IntegrationTests.Profiles;

/// <summary>People change their number and delete their account only with a code sent for
/// that purpose. Deletion signs out at once, can be withdrawn by signing in, and then erases.</summary>
public sealed class AccountPrivacyHttpTests
{
    private static readonly string[] Staff = ["cus-01.listRiders"];

    [PostgresFact]
    public async Task PhoneChangeAndDeletionNeedTheirOwnCode()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_privacy_" + Guid.NewGuid().ToString("N") + "_test";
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
                await using (var tx = await new EfUnitOfWork(db).BeginAsync("privacy-test", default))
                {
                    new ZoneRepository(db).Add(zone);
                    db.AddRange(tariff, quote, trip);
                    db.Add(new SupportTicket(rider.Id, TicketRequesterRole.Rider, "Question", "other", "Where is my receipt?", clock.Now, tripId));
                    db.Add(new SupportTicket(stranger.Id, TicketRequesterRole.Rider, "Other", "other", "Hello there", clock.Now));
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
            settings["Identity:OtpHashKey"] = new string('k', 40);
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddNuqla();
            builder.Services.AddFleetCatalog();
            Nuqla.Api.Support.SupportServiceRegistration.AddSupportRepository(builder.Services);
            builder.Services.RemoveAll<TimeProvider>();
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>();
            var composition = CashCycleComposition.Configure(builder);
            var sms = new TestSmsSender();
            var files = new Storage.MemoryS3();
            builder.Services.AddHttpClient("private-storage").ConfigurePrimaryHttpMessageHandler(() => files);
            builder.Services.RemoveAll<IOtpSender>(); builder.Services.AddSingleton<IOtpSender>(sms);
            await using var app = builder.Build();
            // No per-address request limit here: it counts real minutes, and this test sends many requests at once.
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseAuthorization();
            composition.Map(app);
            Nuqla.Api.Identity.IdentityEndpoints.MapIdentity(app);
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

            async Task<string?> Error(Task<HttpResponseMessage> pending)
            {
                using var response = await pending;
                Assert.False(response.IsSuccessStatusCode);
                return (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("code").GetString();
            }

            // A new number is proved by a code sent to that number.
            const string change = "/me/phone-change/challenge", confirm = "/me/phone-change/confirm", fresh = "+967770000009";
            await Refused(400, Send(HttpMethod.Post, change, stranger, new PhoneChangeRequest("+14155550100")));
            await Refused(400, Send(HttpMethod.Post, change, stranger, new PhoneChangeRequest(stranger.Phone)));
            var sent = await Ok<OtpChallenge>(Send(HttpMethod.Post, change, stranger, new PhoneChangeRequest(fresh)));
            Assert.Equal("rate_limited", await Error(Send(HttpMethod.Post, change, stranger, new PhoneChangeRequest(fresh))));
            var code = sms.Codes[sent.ChallengeId]; var wrong = code[0] == '1' ? "2" + code[1..] : "1" + code[1..];
            Assert.Equal("verification_invalid", await Error(Send(HttpMethod.Post, confirm, stranger, new PhoneChangeConfirmation(sent.ChallengeId, wrong), 2)));
            // Neither another person, nor sign-in, nor deletion may use this code.
            Assert.Equal("verification_invalid", await Error(Send(HttpMethod.Post, confirm, rider, new PhoneChangeConfirmation(sent.ChallengeId, code), 2)));
            Assert.Equal("verification_invalid", await Error(Send(HttpMethod.Post, "/auth/otp/verify", null, new OtpVerify(sent.ChallengeId, code))));
            Assert.Equal("verification_invalid", await Error(Send(HttpMethod.Post, "/me/deletion", stranger, new AccountDeletionRequest(sent.ChallengeId, code))));
            await Refused(412, Send(HttpMethod.Post, confirm, stranger, new PhoneChangeConfirmation(sent.ChallengeId, code), 9));
            var key = Guid.NewGuid().ToString("N");
            var moved = await Ok<Profile>(Send(HttpMethod.Post, confirm, stranger, new PhoneChangeConfirmation(sent.ChallengeId, code), 2, key));
            Assert.Equal((fresh, 3), (moved.Phone, moved.Version));
            Assert.Equal(fresh, (await Ok<Profile>(Send(HttpMethod.Post, confirm, stranger, new PhoneChangeConfirmation(sent.ChallengeId, code), 2, key))).Phone);
            Assert.Equal("verification_invalid", await Error(Send(HttpMethod.Post, confirm, stranger, new PhoneChangeConfirmation(sent.ChallengeId, code), 3)));
            // A used code answers only the request that used it: no other key reaches its check, so it cannot be guessed at.
            int Attempts() { using var db = Context(); return db.Set<AccountChallenge>().AsNoTracking().Single(c => c.Id == sent.ChallengeId).Attempts; }
            var tried = Attempts();
            for (var i = 0; i < 3; i++)
                Assert.Equal("verification_invalid", await Error(Send(HttpMethod.Post, confirm, stranger, new PhoneChangeConfirmation(sent.ChallengeId, wrong), 3)));
            Assert.Equal(tried, Attempts());
            Assert.Equal((fresh, 3L), (await Ok<Profile>(Send(HttpMethod.Post, confirm, stranger, new PhoneChangeConfirmation(sent.ChallengeId, code), 2, key))) is var replayed ? (replayed.Phone, replayed.Version) : default);
            await using (var db = Context()) Assert.Equal(1, await db.IdempotencyRecords.CountAsync(r => r.ActorId == stranger.Id && r.OperationId == "confirmPhoneChange"));

            // A number that already has an account of the same kind is refused, and only once proved.
            clock.Now = clock.Now.AddMinutes(2);
            var taken = await Ok<OtpChallenge>(Send(HttpMethod.Post, change, stranger, new PhoneChangeRequest(rider.Phone)));
            Assert.Equal("state_conflict", await Error(Send(HttpMethod.Post, confirm, stranger, new PhoneChangeConfirmation(taken.ChallengeId, sms.Codes[taken.ChallengeId]), 3)));

            // Deletion waits for the trip, then needs its own code; five wrong guesses end that code.
            const string challenge = "/me/deletion/challenge", delete = "/me/deletion";
            await Refused(403, Send(HttpMethod.Post, challenge, owner));
            await Refused(409, Send(HttpMethod.Post, challenge, rider));
            clock.Now = clock.Now.AddMinutes(2);
            var first = await Ok<OtpChallenge>(Send(HttpMethod.Post, challenge, stranger));
            var right = sms.Codes[first.ChallengeId]; var bad = right[0] == '1' ? "2" + right[1..] : "1" + right[1..];
            for (var i = 0; i < 5; i++) await Refused(400, Send(HttpMethod.Post, delete, stranger, new AccountDeletionRequest(first.ChallengeId, bad)));
            await Refused(400, Send(HttpMethod.Post, delete, stranger, new AccountDeletionRequest(first.ChallengeId, right)));

            async Task Delete()
            {
                clock.Now = clock.Now.AddMinutes(61);
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                    tokens[stranger.Id] = scope.ServiceProvider.GetRequiredService<SessionService>().Create(await db.Set<UserAccount>().SingleAsync(a => a.Id == stranger.Id)).AccessToken;
                    await db.SaveChangesAsync();
                }
                var proof = await Ok<OtpChallenge>(Send(HttpMethod.Post, challenge, stranger));
                await Refused(400, Send(HttpMethod.Post, delete, stranger, new AccountDeletionRequest(proof.ChallengeId, sms.Codes[proof.ChallengeId], "made_up")));
                var receipt = await Ok<DeletionReceipt>(Send(HttpMethod.Post, delete, stranger, new AccountDeletionRequest(proof.ChallengeId, sms.Codes[proof.ChallengeId], "privacy")));
                Assert.Equal("requested", receipt.Status);
                await Refused(401, Send(HttpMethod.Get, "/tickets", stranger));
            }
            async Task<int> Erase()
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<AccountPrivacyService>().EraseDueAsync(default);
            }
            await using (var db = Context())
            {
                db.Add(new SavedLocation(stranger.Id, "Home", "home", Guid.NewGuid(), "Home", "A street", 15.3, 44.2));
                await db.SaveChangesAsync();
            }
            // A support photo that was never sent, refused for its real type after the scan already kept a copy of it.
            var unsent = new SupportAttachment(stranger.Id, "receipt.png", "image/png", 9, new string('c', 64), clock.Now);
            unsent.BeginVerification(stranger.Id, clock.Now); unsent.ApplyVerifiedEvidence(new string('c', 64), 9, "image/jpeg", new string('c', 64), true);
            Assert.Equal(AttachmentUploadStatus.Rejected, unsent.Status);
            await using (var db = Context()) { db.Add(unsent); await db.SaveChangesAsync(); }
            files.Objects[$"/nuqla-private/incoming/{unsent.Id:N}"] = ([1], "image/png");
            files.Objects[$"/nuqla-private/verified/{unsent.Id:N}/{new string('c', 64)}"] = ([1], "image/png");
            await Delete();
            Assert.Equal(0, await Erase());

            // Signing in within the waiting time withdraws the request.
            var back = await Ok<OtpChallenge>(Send(HttpMethod.Post, "/auth/otp", null, new OtpRequest(fresh, "signIn", "rider")));
            Assert.Equal(stranger.Id, (await Ok<Session>(Send(HttpMethod.Post, "/auth/otp/verify", null, new OtpVerify(back.ChallengeId, sms.Codes[back.ChallengeId])))).ActorId);
            await using (var db = Context()) Assert.False(await db.Set<AccountDeletion>().AnyAsync());

            await Delete();
            clock.Now = clock.Now.AddDays(31);
            Assert.Equal(1, await Erase()); Assert.Equal(0, await Erase());
            await using (var db = Context())
            {
                var gone = await db.Set<UserAccount>().SingleAsync(a => a.Id == stranger.Id);
                Assert.Equal(("", null, null), (gone.FullName, gone.Email, gone.EmergencyPhone));
                Assert.DoesNotContain("77000", gone.Phone, StringComparison.Ordinal);
                Assert.False(await db.Set<SavedLocation>().AnyAsync(p => p.ActorId == stranger.Id));
                Assert.False(await db.IdempotencyRecords.AnyAsync(r => r.ActorId == stranger.Id));
                Assert.False(await db.Set<LoginChallenge>().AnyAsync(c => c.Phone == fresh));
                Assert.True(await db.Set<SupportTicket>().AnyAsync(x => x.RequesterId == stranger.Id));
                Assert.Equal("deleted", (await db.Set<SupportAttachment>().SingleAsync(f => f.Id == unsent.Id)).FileName);
            }
            Assert.Empty(files.Objects);
            // The number is free again and belongs to a new, empty account.
            var again = await Ok<OtpChallenge>(Send(HttpMethod.Post, "/auth/otp", null, new OtpRequest(fresh, "signUp", "rider")));
            Assert.NotEqual(stranger.Id, (await Ok<Session>(Send(HttpMethod.Post, "/auth/otp/verify", null, new OtpVerify(again.ChallengeId, sms.Codes[again.ChallengeId])))).ActorId);

            // A captain's identity, its photo, the plate and the last place go as well, once the photo is really gone.
            clock.Now = clock.Now.AddMinutes(5);
            var digest = new string('a', 64);
            var photo = new SupportAttachment(captain.Id, "my-identity.png", "image/png", 9, digest, clock.Now, SupportAttachment.IdentityPurpose);
            photo.BeginVerification(captain.Id, clock.Now); photo.ApplyVerifiedEvidence(digest, 9, "image/png", digest, true);
            var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
            await using (var db = Context())
            {
                var joined = new CaptainRegistrationRecord(captain.Id, global::RouteRegistrationTests.TestCity, clock.Now);
                joined.DeclareIdentity("protected-number", new string('b', 64), clock.Now);
                db.AddRange(category, joined, photo, RegisteredVehicle.RegisterFromEmpty(Guid.NewGuid(), captain.Id, category, "Toyota", "Yaris", "SECRET-PLATE", "White", 4, 2020));
                await db.SaveChangesAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO geography.captain_locations (\"CaptainId\",\"Latitude\",\"Longitude\",\"RecordedAt\",\"AccuracyMeters\",\"Sequence\") VALUES ({captain.Id},15.3,44.2,{clock.Now},5,1)");
            }
            files.Objects[$"/nuqla-private/incoming/{photo.Id:N}"] = ([1], "image/png");
            files.Objects[$"/nuqla-private/verified/{photo.Id:N}/{digest}"] = ([1], "image/png");
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                tokens[captain.Id] = scope.ServiceProvider.GetRequiredService<SessionService>().Create(await db.Set<UserAccount>().SingleAsync(a => a.Id == captain.Id)).AccessToken;
                await db.SaveChangesAsync();
            }
            var leaving = await Ok<OtpChallenge>(Send(HttpMethod.Post, challenge, captain));
            await Ok<DeletionReceipt>(Send(HttpMethod.Post, delete, captain, new AccountDeletionRequest(leaving.ChallengeId, sms.Codes[leaving.ChallengeId])));
            await Refused(401, Send(HttpMethod.Get, "/tickets", captain));
            clock.Now = clock.Now.AddDays(31);
            files.Down = true;
            Assert.Equal(0, await Erase());
            await using (var db = Context()) Assert.Equal(captain.Phone, (await db.Set<UserAccount>().SingleAsync(a => a.Id == captain.Id)).Phone);
            files.Down = false;
            Assert.Equal(1, await Erase());
            Assert.Empty(files.Objects);
            await using (var db = Context())
            {
                Assert.Equal("", (await db.Set<UserAccount>().SingleAsync(a => a.Id == captain.Id)).FullName);
                var joined = await db.Set<CaptainRegistrationRecord>().SingleAsync(r => r.CaptainId == captain.Id);
                Assert.Null(joined.ProtectedNationalNumber); Assert.Null(joined.NationalNumberFingerprint);
                var car = await db.Set<RegisteredVehicle>().SingleAsync(v => v.CaptainId == captain.Id);
                Assert.Equal((RegisteredVehicle.ErasedPlate, VehicleApproval.Disabled), (car.Plate, car.Approval));
                var kept = await db.Set<SupportAttachment>().SingleAsync(f => f.OwnerId == captain.Id);
                Assert.Equal(("deleted", null), (kept.FileName, kept.ObjectVersion));
                Assert.Equal(0, await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM geography.captain_locations").SingleAsync());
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
