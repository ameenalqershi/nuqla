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
using Nuqla.Api.Pricing;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Pricing;

/// <summary>The real host composition: one person proposes a price, another applies
/// exactly that price, and nobody reaches a tariff of another city.</summary>
public sealed class PricingApprovalHttpTests
{
    [PostgresFact]
    public async Task ASecondStaffMemberAppliesExactlyTheProposedPrice()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_price_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        // A clock finer than the database stores.
        var clock = new TestClock { Now = new DateTimeOffset(2026, 12, 17, 4, 0, 0, TimeSpan.Zero).AddTicks(1234567) };
        var city = global::RouteRegistrationTests.TestCity; var elsewhere = Guid.NewGuid();
        UserAccount Control(string name)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null);
            account.SetPermissions(["prc-01.listPricing", "prc-01.updatePricing", "prc-01.requestPricingApproval"]);
            return account;
        }
        var owner = Control("owner"); var second = Control("second"); var foreign = Control("foreign"); var reader = Control("reader");
        reader.SetPermissions(["prc-01.listPricing"]);
        var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, 400, 180, 20, 800, 20, 12000, 1500, clock.Now.AddDays(-1), true);
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, second, foreign, reader, tariff);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", OperationAuthorization.AllControlPermissions(), clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 1)).Id;
                db.Add(new StaffAssignment(second.Id, role, city, "second@example.test", owner.Id, clock.Now));
                db.Add(new StaffAssignment(reader.Id, role, city, "reader@example.test", owner.Id, clock.Now));
                db.Add(new StaffAssignment(foreign.Id, role, elsewhere, "foreign@example.test", owner.Id, clock.Now));
                await db.SaveChangesAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO geography.service_zones("Id","CityId","Name","PolygonJson","Enabled","PriceMultiplierBasisPoints","Version")
                    VALUES({tariff.ZoneId},{city},'Sanaa','[[15.2,44.1],[15.2,44.3],[15.4,44.3],[15.4,44.1]]'::jsonb,true,10000,1)
                    """);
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
            app.MapPricing();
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
                using var request = new HttpRequestMessage(method, "/api/v1/pricing-rules" + path);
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
            async Task<PricingRule> Rule(UserAccount who) => Assert.Single((await Ok<PricingRulePage>(Send(HttpMethod.Get, "", who))).Items);

            var starts = new DateTimeOffset(2026, 12, 17, 21, 0, 0, TimeSpan.Zero);
            var input = new PricingRuleInput(new(450, "YER"), new(180, "YER"), new(20, "YER"), new(800, "YER"), new(20, "YER"), 12000, 1200, starts, true);
            string request = $"/{tariff.Id}/approval-requests", rule = $"/{tariff.Id}";
            var unchanged = input with { BaseFare = new(400, "YER"), CommissionBasisPoints = 1500 };
            await Refused(403, Send(HttpMethod.Post, request, reader, input, 1));
            await Refused(403, Send(HttpMethod.Post, request, foreign, input, 1));
            await Refused(400, Send(HttpMethod.Post, request, owner, unchanged, 1));
            await Refused(400, Send(HttpMethod.Post, request, owner, input with { EffectiveFrom = clock.Now.AddMinutes(-1) }, 1));
            await Refused(412, Send(HttpMethod.Post, request, owner, input, 2));
            await Refused(403, Send(HttpMethod.Put, rule, second, input, 1));

            var key = Guid.NewGuid().ToString("N");
            var approval = await Ok<Approval>(Send(HttpMethod.Post, request, owner, input, 1, key));
            Assert.Equal((approval.Id, "pending", starts), (approval.Id, approval.Status, approval.ExpiresAt));
            Assert.Equal(approval, await Ok<Approval>(Send(HttpMethod.Post, request, owner, input, 1, key)));
            var waiting = await Rule(second);
            // The proposal changes nothing until it is approved, and only editors of that city see it.
            Assert.Equal((400, 1L), (waiting.BaseFare.MinorUnits, waiting.Version));
            Assert.Equal((input, owner.Id, "owner"), (waiting.PendingChange!.Input, waiting.PendingChange.RequesterId, waiting.PendingChange.RequesterName));
            Assert.Equal("Sanaa", waiting.ZoneName);
            Assert.Null((await Rule(reader)).PendingChange);
            // Staff of another city do not even see the tariff.
            Assert.Empty((await Ok<PricingRulePage>(Send(HttpMethod.Get, "", foreign))).Items);
            await Refused(403, Send(HttpMethod.Put, rule, owner, input, 1));
            await Refused(403, Send(HttpMethod.Put, rule, foreign, input, 1));
            await Refused(403, Send(HttpMethod.Put, rule, second, input with { CommissionBasisPoints = 1300 }, 1));

            // A newer proposal replaces the first, so its author can no longer approve.
            var counter = input with { BaseFare = new(425, "YER") };
            await Ok<Approval>(Send(HttpMethod.Post, request, second, counter, 1));
            await Refused(403, Send(HttpMethod.Put, rule, owner, input, 1));
            await Refused(403, Send(HttpMethod.Put, rule, second, counter, 1));
            var applied = await Ok<PricingRule>(Send(HttpMethod.Put, rule, owner, counter, 1));
            Assert.Equal((425, 1200, 2L, starts), (applied.BaseFare.MinorUnits, applied.CommissionBasisPoints, applied.Version, applied.EffectiveFrom));
            await Refused(412, Send(HttpMethod.Put, rule, owner, counter, 1));
            Assert.Null((await Rule(second)).PendingChange);

            // Nothing can be approved after the proposal has ended.
            var late = counter with { BaseFare = new(500, "YER"), EffectiveFrom = starts.AddDays(10) };
            var lapsing = await Ok<Approval>(Send(HttpMethod.Post, request, owner, late, 2));
            clock.Now = lapsing.ExpiresAt.AddSeconds(-1);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                // The earlier sessions ended days ago.
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                tokens[second.Id] = scope.ServiceProvider.GetRequiredService<SessionService>().Create(await db.Set<UserAccount>().SingleAsync(a => a.Id == second.Id)).AccessToken;
                await db.SaveChangesAsync();
            }
            Assert.NotNull((await Rule(second)).PendingChange);
            clock.Now = lapsing.ExpiresAt;
            Assert.Null((await Rule(second)).PendingChange);
            await Refused(403, Send(HttpMethod.Put, rule, second, late, 2));

            await using (var db = Context())
            {
                Assert.Equal(2, await db.Set<FareTariff>().CountAsync(t => t.Id == tariff.Id));
                var log = await db.Set<AuditEntry>().Where(a => a.ResourceType == "tariff").OrderBy(a => a.OccurredAt).ToListAsync();
                Assert.Equal(["tariff.propose", "tariff.propose", "tariff.propose", "tariff.update"], log.Select(a => a.Action).Order(StringComparer.Ordinal));
                var change = Assert.Single(log, a => a.Action == "tariff.update");
                Assert.Equal(owner.Id, change.ActorId);
                Assert.Contains("عمولة 15%", change.Before); Assert.Contains("عمولة 12%", change.After);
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
