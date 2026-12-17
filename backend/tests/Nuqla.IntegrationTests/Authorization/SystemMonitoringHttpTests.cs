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
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Monitoring;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Authorization;

/// <summary>Screens 47 and 66: the status comes from real calls, and the stored policy governs staff sign-in.</summary>
public sealed class SystemMonitoringHttpTests
{
    [PostgresFact]
    public async Task ThePolicyGovernsStaffSessionsAndTheStatusFollowsRealCalls()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_security_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero) };
        UserAccount Control(string name)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null);
            account.SetPermissions(["id-02.getSecurityPolicy", "id-02.updateSecurityPolicy", "adm-02.systemStatus"]);
            return account;
        }
        var owner = Control("owner"); var city = Control("city"); var outsider = Control("outsider");
        var rider = new UserAccount(Guid.NewGuid(), "+967770000001", "rider", clock.Now);
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, city, outsider, rider);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", OperationAuthorization.AllControlPermissions(), clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 1)).Id;
                db.Add(new StaffAssignment(city.Id, role, global::RouteRegistrationTests.TestCity, "city@example.test", owner.Id, clock.Now));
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
                Assert.Equal(status, (int)response.StatusCode);
            }
            var start = await Ok<SecurityPolicy>(Send(HttpMethod.Get, "/security/policy", city));
            Assert.Equal((30, 5, true, true, 1L), (start.SessionMinutes, start.MaxLoginAttempts, start.StaffMfaRequired, start.FinancialApprovalRequired, start.Version));
            await Refused(403, Send(HttpMethod.Get, "/security/policy", outsider));
            await Refused(403, Send(HttpMethod.Get, "/security/policy", rider));
            var input = new SecurityPolicyInput(StaffMfaRequired: true, SessionMinutes: 20, MaxLoginAttempts: 3, FinancialApprovalRequired: true);
            async Task<HttpResponseMessage> Put(UserAccount who, SecurityPolicyInput value, long version, string? key = null)
            {
                using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/security/policy") { Content = JsonContent.Create(value) };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens[who.Id]);
                request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString("N"));
                request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
                return await client.SendAsync(request);
            }
            await Refused(403, Put(city, input, 1));
            await Refused(400, Put(owner, input with { StaffMfaRequired = false }, 1));
            await Refused(400, Put(owner, input with { FinancialApprovalRequired = false }, 1));
            await Refused(400, Put(owner, input with { SessionMinutes = 1 }, 1));
            await Refused(412, Put(owner, input, 4));

            // A session that began under the old limit also obeys the new one.
            async Task<Session> SignIn()
            {
                await using var scope = app.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var session = scope.ServiceProvider.GetRequiredService<SessionService>().Create(await db.Set<UserAccount>().SingleAsync(a => a.Id == city.Id));
                await db.SaveChangesAsync();
                return session;
            }
            async Task<Session> Renew(string token)
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<SessionService>().RefreshAsync(token, default);
            }
            var before = await SignIn();
            var key = Guid.NewGuid().ToString("N");
            Assert.Equal(2, (await Ok<SecurityPolicy>(Put(owner, input, 1, key))).Version);
            Assert.Equal(2, (await Ok<SecurityPolicy>(Put(owner, input, 1, key))).Version);
            var first = clock.Now;
            clock.Now = first.AddMinutes(9);
            var renewed = await Renew(before.RefreshToken);
            Assert.Equal(clock.Now.AddMinutes(10), renewed.ExpiresAt);
            clock.Now = clock.Now.AddMinutes(19);
            renewed = await Renew(renewed.RefreshToken);
            clock.Now = clock.Now.AddMinutes(20);
            await Assert.ThrowsAsync<AppFault>(() => Renew(renewed.RefreshToken));
            // Riders keep their long session.
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                scope.ServiceProvider.GetRequiredService<SessionService>().Create(await db.Set<UserAccount>().SingleAsync(a => a.Id == rider.Id));
                await db.SaveChangesAsync();
                Assert.Equal(clock.Now.AddDays(30), await db.Set<LoginSession>().Where(s => s.ActorId == rider.Id).MaxAsync(s => s.RefreshExpiresAt));
                // Three wrong passwords now lock the account.
                var secrets = (SecretService)scope.ServiceProvider.GetRequiredService<ISecretService>();
                db.Add(new AdminCredential(city.Id, "city@example.test", secrets.HashPassword("a-long-test-only-password"), secrets.ProtectTotp("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ")));
                await db.SaveChangesAsync();
            }
            async Task<int> Guess()
            {
                await using var scope = app.Services.CreateAsyncScope();
                return (await Assert.ThrowsAsync<AppFault>(() => scope.ServiceProvider.GetRequiredService<AdminLoginService>()
                    .LoginAsync(new("city@example.test", "wrong-password", "000000"), default))).Status;
            }
            foreach (var status in new[] { 401, 401, 401, 429 }) Assert.Equal(status, await Guess());

            clock.Now = first;
            var health = app.Services.GetRequiredService<ServiceHealth>();
            string Of(SystemStatus status, string name) => status.Services.Single(s => s.ServiceName == name).Status;
            var calm = await Ok<SystemStatus>(Send(HttpMethod.Get, "/system/status", city));
            Assert.Equal(("healthy", 0, null), (calm.Status, calm.PendingJobs, calm.LastIncidentSummary));
            // Nothing is claimed for services this deployment does not have.
            Assert.Equal(("healthy", "unavailable", "unavailable"), (Of(calm, "maps"), Of(calm, "payments"), Of(calm, "push")));
            await Refused(403, Send(HttpMethod.Get, "/system/status", outsider));
            await Refused(403, Send(HttpMethod.Get, "/system/status", rider));

            // The observer judges real provider replies by their status.
            using var provider = new HttpClient(new ProviderCallObserver(health) { InnerHandler = new Replies() });
            async Task Call(string code) { using var _ = await provider.GetAsync("https://routes.googleapis.com/" + code); }
            await Call("403");
            var failing = await Ok<SystemStatus>(Send(HttpMethod.Get, "/system/status", city));
            Assert.Equal(("degraded", "degraded"), (failing.Status, Of(failing, "maps")));
            Assert.Contains("ما زالت متعثرة", failing.LastIncidentSummary);
            await Call("500"); await Call("429");
            Assert.Equal("unavailable", Of(await Ok<SystemStatus>(Send(HttpMethod.Get, "/system/status", city)), "maps"));
            await Call("404");
            var over = await Ok<SystemStatus>(Send(HttpMethod.Get, "/system/status", city));
            Assert.Equal("healthy", Of(over, "maps"));
            Assert.Contains("عادت للعمل", over.LastIncidentSummary);
        }
        finally
        {
            await using var db = Context();
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class Replies : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            return Task.FromResult(new HttpResponseMessage((System.Net.HttpStatusCode)int.Parse(request.RequestUri!.AbsolutePath[1..], System.Globalization.CultureInfo.InvariantCulture)));
        }
    }
}
