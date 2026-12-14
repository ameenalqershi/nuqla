using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Nuqla.Api.Composition;
using Nuqla.Api.Pricing;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Pricing;

// Actual HTTP/session and migrated PostgreSQL. Approval tables are isolated
// test stand-ins, not the production ID-02/ADM-02 authority.
public sealed class ScopedPricingHttpTests
{
    [PostgresFact]
    public async Task UpdateRequiresExactApprovedDigestAndRollsBackAuditAndConsumptionTogether()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_prc_admin_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        await using var setup = new NuqlaDbContext(options.Options);
        var created = false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await DatabaseMigrator.MigrateAsync(setup);
            await setup.Database.ExecuteSqlRawAsync("""
                CREATE TABLE pricing.test_approvals(
                    id uuid PRIMARY KEY, digest text NOT NULL, requester uuid NOT NULL,
                    approver uuid NOT NULL, consumed boolean NOT NULL DEFAULT false);
                CREATE TABLE pricing.test_audits(
                    id uuid PRIMARY KEY, proposal uuid UNIQUE NOT NULL REFERENCES pricing.test_approvals(id),
                    tariff uuid NOT NULL, digest text NOT NULL);
                """);
            var state = new State();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Nuqla"] = cs.ConnectionString;
            builder.AddNuqla();
            builder.Services.AddSingleton(state);
            builder.Services.AddScoped<IPricingAdministrationAuthority, Authority>();
            builder.Services.AddScoped<ScopedPricingAdministration>();
            await using var app = builder.Build();
            app.UseExceptionHandler();
            app.UseRouting();
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();
            app.MapPricing();
            app.MapScopedPricingAdministration();
            await app.StartAsync();

            var admin = await Seed(app, "control", "prc-01.updatePricing", "prc-01.listPricing");
            var requester = await Seed(app, "control", "prc-01.listPricing");
            var rider = await Seed(app, "rider");
            state.Approver = admin.ActorId;
            var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
                100, 200, 60, 0, 30, 15000, 1250, now, true);
            setup.Add(tariff);
            await setup.SaveChangesAsync();
            var before = new PricingRule(tariff.Id, tariff.ZoneId, tariff.CategoryId, new(100, "YER"),
                new(200, "YER"), new(60, "YER"), new(0, "YER"), 1250, true, 1, new(30, "YER"), 15000, now);
            var input = new PricingRuleInput(new(200, "YER"), new(200, "YER"), new(60, "YER"),
                new(0, "YER"), new(30, "YER"), 15000, 1250, now.AddMinutes(10).AddTicks(1234560), true);
            var after = before with { BaseFare = input.BaseFare, Version = 2, EffectiveFrom = input.EffectiveFrom };
            var digest = ScopedPricingAdministration.ComputeDigest(before, after);
            var proposal = Guid.NewGuid();
            await setup.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO pricing.test_approvals(id,digest,requester,approver) VALUES({proposal},{digest},{requester.ActorId},{admin.ActorId})");
            using var client = app.GetTestClient();
            var path = "/api/v1/pricing-rules/" + tariff.Id;
            async Task<HttpResponseMessage> Put(string? token, PricingRuleInput body, long? version = 1)
            {
                using var req = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
                if (token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (version.HasValue) req.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version.Value}\""));
                return await client.SendAsync(req);
            }
            async Task Expect(string? token, PricingRuleInput body, HttpStatusCode status, long? version = 1)
            {
                using var response = await Put(token, body, version);
                Assert.Equal(status, response.StatusCode);
            }
            Task<int> Audits() => setup.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pricing.test_audits").SingleAsync();
            Task<int> Consumed() => setup.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pricing.test_approvals WHERE consumed").SingleAsync();
            await Expect(null, input, HttpStatusCode.Unauthorized);
            await Expect(rider.AccessToken, input, HttpStatusCode.Forbidden);
            await Expect(requester.AccessToken, input, HttpStatusCode.Forbidden);
            await Expect(admin.AccessToken, input, HttpStatusCode.BadRequest, null);
            await Expect(admin.AccessToken, input with { EffectiveFrom = input.EffectiveFrom.AddTicks(1) }, HttpStatusCode.BadRequest);
            Assert.Equal(0, await Audits());
            Assert.Equal(0, await Consumed());
            await Expect(admin.AccessToken, input with { BaseFare = new(201, "YER") }, HttpStatusCode.Forbidden);
            state.InvalidReceipt = true;
            await Expect(admin.AccessToken, input, HttpStatusCode.Forbidden);
            Assert.Equal(0, await Audits());
            Assert.Equal(0, await Consumed());
            Assert.Equal(1, await setup.Set<FareTariff>().CountAsync(t => t.Id == tariff.Id));
            state.InvalidReceipt = false;
            using var success = await Put(admin.AccessToken, input);
            success.EnsureSuccessStatusCode();
            Assert.Equal("\"2\"", success.Headers.ETag?.Tag);
            Assert.Equal(after, WireValidator.FromEmbeddedContract().Decode<PricingRule>(await success.Content.ReadAsStringAsync()));
            Assert.Equal(1, await Audits());
            Assert.Equal(1, await Consumed());
            var persisted = await setup.Set<FareTariff>().AsNoTracking()
                .SingleAsync(t => t.Id == tariff.Id && t.Version == 2);
            Assert.Equal(input.EffectiveFrom, persisted.EffectiveFrom);
            var persistedRule = after with { EffectiveFrom = persisted.EffectiveFrom };
            Assert.Equal(digest, ScopedPricingAdministration.ComputeDigest(before, persistedRule));
            await Expect(admin.AccessToken, input, HttpStatusCode.PreconditionFailed);
            state.Revoked = true;
            await Expect(admin.AccessToken, input, HttpStatusCode.Forbidden, 2);
            Assert.Equal(1, await Audits());
            Assert.Equal(2, await setup.Set<FareTariff>().CountAsync(t => t.Id == tariff.Id));
        }
        finally { if (created) await setup.Database.EnsureDeletedAsync(); }
    }

    private static async Task<Session> Seed(WebApplication app, string role, params string[] permissions)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var account = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), role, DateTimeOffset.UtcNow);
        if (role == "control") account.SetPermissions(permissions);
        db.Add(account);
        var session = scope.ServiceProvider.GetRequiredService<SessionService>().Create(account);
        await db.SaveChangesAsync();
        return session;
    }

    public sealed class State
    {
        public Guid Approver;
        public bool InvalidReceipt, Revoked;
    }

    public sealed class Authority(NuqlaDbContext db, State state) : IPricingAdministrationAuthority
    {
        public Task<bool> CanAccessAsync(AuthenticatedActor actor, Guid tariffId, CancellationToken ct) =>
            Task.FromResult(actor.Id == state.Approver && !state.Revoked);
        public async Task<PricingApprovalReceipt?> StageApprovedChangeAsync(AuthenticatedActor actor, PricingChange change, CancellationToken ct)
        {
            Assert.NotNull(db.Database.CurrentTransaction);
            var rows = await db.Database.SqlQuery<ApprovalRow>($"""
                SELECT id AS "Id", requester AS "Requester" FROM pricing.test_approvals
                WHERE digest={change.Digest} AND approver={actor.Id} AND NOT consumed
                """).ToListAsync(ct);
            if (rows.Count != 1) return null;
            var row = rows[0];
            Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE pricing.test_approvals SET consumed=true WHERE id={row.Id} AND NOT consumed", ct));
            var audit = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO pricing.test_audits(id,proposal,tariff,digest) VALUES({audit},{row.Id},{change.After.Id},{change.Digest})", ct);
            return new(row.Id, state.InvalidReceipt ? Guid.Empty : audit, row.Requester, actor.Id,
                change.Digest, DateTimeOffset.UtcNow.AddMinutes(1));
        }
        public sealed class ApprovalRow
        {
            public Guid Id { get; set; }
            public Guid Requester { get; set; }
        }
    }
}
