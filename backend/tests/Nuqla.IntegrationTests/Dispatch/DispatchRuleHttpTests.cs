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
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Dispatch;

/// <summary>Screens 14 and 31: staff read the dispatch rules, and only staff of all cities change them.</summary>
public sealed class DispatchRuleHttpTests
{
    [PostgresFact]
    public async Task OnlyStaffOfAllCitiesChangeTheRulesAndEveryChangeIsRecorded()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_rules_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero) };
        UserAccount Control(string name)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null);
            account.SetPermissions(["dsp-01.listDispatchRules", "dsp-01.updateDispatch"]);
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
            var rule = Assert.Single((await Ok<DispatchRulePage>(Send(HttpMethod.Get, "/dispatch-rules", city))).Items);
            // Before the first change the deployment's timeout and limit apply.
            Assert.Equal((5000, 60, 2, 1L), (rule.RadiusMeters, rule.OfferTimeoutSeconds, rule.MaxAttempts, rule.Version));
            await Refused(403, Send(HttpMethod.Get, "/dispatch-rules", outsider));
            await Refused(403, Send(HttpMethod.Get, "/dispatch-rules", rider));

            var path = "/dispatch-rules/" + rule.Id;
            var input = new DispatchRuleInput(RadiusMeters: 4000, OfferTimeoutSeconds: 20, MaxAttempts: 2, EtaWeightBasisPoints: 5000,
                DistanceWeightBasisPoints: 2000, RatingWeightBasisPoints: 1000, FairnessWeightBasisPoints: 2000);
            await Refused(403, Send(HttpMethod.Put, path, city, input, 1));
            await Refused(403, Send(HttpMethod.Put, path, outsider, input, 1));
            await Refused(400, Send(HttpMethod.Put, path, owner, input with { EtaWeightBasisPoints = 5100 }, 1));
            await Refused(400, Send(HttpMethod.Put, path, owner, input with { OfferTimeoutSeconds = 1 }, 1));
            await Refused(404, Send(HttpMethod.Put, "/dispatch-rules/" + Guid.NewGuid(), owner, input, 1));
            await Refused(412, Send(HttpMethod.Put, path, owner, input, 2));
            // Two people saving at once: one wins, the other must review the new values.
            var race = await Task.WhenAll(Send(HttpMethod.Put, path, owner, input, 1), Send(HttpMethod.Put, path, owner, input with { MaxAttempts = 3 }, 1));
            Assert.Equal([200, 412], race.Select(r => (int)r.StatusCode).Order());
            var saved = Assert.Single((await Ok<DispatchRulePage>(Send(HttpMethod.Get, "/dispatch-rules", city))).Items);
            Assert.Equal((4000, 20, 2L), (saved.RadiusMeters, saved.OfferTimeoutSeconds, saved.Version));
            Assert.Equal(3, (await Ok<DispatchRule>(Send(HttpMethod.Put, path, owner, input with { RadiusMeters = 6000 }, 2))).Version);
            await using var check = Context();
            var entries = await check.Set<AuditEntry>().Where(a => a.Action == "dispatch.update").ToListAsync();
            Assert.Equal(2, entries.Count);
            Assert.All(entries, e => Assert.Equal(owner.Id, e.ActorId));
        }
        finally
        {
            await using var db = Context();
            await db.Database.EnsureDeletedAsync();
        }
    }
}
