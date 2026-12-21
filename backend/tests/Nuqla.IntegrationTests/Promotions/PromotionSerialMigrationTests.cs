using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Composition;
using Nuqla.Api.Promotions;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using FareQuote = Nuqla.Domain.Pricing.FareQuote;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Persistence;
using Npgsql;

namespace Nuqla.IntegrationTests.Promotions;

// Serial migration qualification using actual production model and session authentication.
// Only the test host maps the prepared operations. No production route activation.
public sealed class PromotionSerialMigrationTests
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();

    [Fact]
    public void PromotionStorageFollowsFleetAndMatchesCurrentModel()
    {
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, "Host=localhost;Database=nuqla_test;Username=nuqla_test");
        using var db = new NuqlaDbContext(options.Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var migrations = db.Database.GetMigrations().ToArray();
        var promotionIndex = Array.FindIndex(migrations, x => x.EndsWith("_PromotionStorage", StringComparison.Ordinal));
        Assert.True(promotionIndex > 0);
        Assert.Equal("20261213044008_FleetStorage", migrations[promotionIndex - 1]);
        Assert.EndsWith("_PromotionQuoteIntegrity", migrations[promotionIndex + 1], StringComparison.Ordinal);
        Assert.Contains(db.Model.FindEntityType(typeof(QuotedCoupon))!.GetForeignKeys(), fk =>
            fk.PrincipalEntityType.ClrType == typeof(FareQuote) &&
            fk.Properties.Select(p => p.Name).SequenceEqual(new[] { "QuoteId", "RiderId", "GrossFareMinor" }) &&
            fk.DeleteBehavior == DeleteBehavior.Restrict);
        Assert.Contains(db.Model.FindEntityType(typeof(CouponRedemption))!.GetForeignKeys(), fk =>
            fk.PrincipalEntityType.ClrType == typeof(QuotedCoupon) &&
            fk.Properties.Select(p => p.Name).SequenceEqual(new[] { "QuoteId", "RiderId", "GrossFareMinor" }) &&
            fk.DeleteBehavior == DeleteBehavior.Restrict);
        foreach (var table in new[] { "catalog", "redemptions", "quote_bindings", "referral_profiles",
            "referral_attributions", "incentive_campaigns", "incentive_assignments", "incentive_settlements" })
            Assert.Contains(db.Model.GetEntityTypes(), e => e.GetSchema() == "promotions" && e.GetTableName() == table);
    }

    [PostgresFact]
    public async Task UpgradePreservesFleetAndPricingAndQualifiesRealSessionCatalogAndReferral()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var connection = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", connection.Database ?? "", StringComparison.Ordinal);
        connection.Database = "nuqla_eng01_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, connection.ConnectionString);
        await using var setup = new NuqlaDbContext(options.Options);
        var created = false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await setup.GetService<IMigrator>().MigrateAsync("20261213044008_FleetStorage");
            var prior = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", DateTimeOffset.UtcNow.AddDays(-2));
            var category = new FleetCategory(Guid.NewGuid(), "Preserved fleet", 4, true, null);
            var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
                100, 200, 60, 0, 30, 10000, 1250, DateTimeOffset.UtcNow, true);
            setup.AddRange(prior, category, tariff);
            await setup.SaveChangesAsync();

            await DatabaseMigrator.MigrateAsync(setup);
            await DatabaseMigrator.MigrateAsync(setup);
            Assert.Empty(await setup.Database.GetPendingMigrationsAsync());
            Assert.Equal(setup.Database.GetMigrations().ToArray(), (await setup.Database.GetAppliedMigrationsAsync()).ToArray());
            await using (var upgraded = new NuqlaDbContext(options.Options))
            {
                Assert.NotNull(await upgraded.Set<UserAccount>().FindAsync(prior.Id));
                Assert.Equal("Preserved fleet", (await upgraded.Set<FleetCategory>().FindAsync(category.Id))!.Name);
                Assert.Equal(tariff.PerKilometer, (await upgraded.Set<FareTariff>().FindAsync(tariff.Id, tariff.Version))!.PerKilometer);
            }

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Nuqla"] = connection.ConnectionString;
            builder.AddNuqla();
            builder.Services.AddPromotionCatalog(new PromotionQuotaPolicy(10, 1));
            builder.Services.AddReferralParticipants(new ReferralSharePolicy("https://example.invalid/invite/"), TimeSpan.FromDays(1));
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication();
            app.UseRateLimiter(); app.UseAuthorization();
            app.MapPromotionCatalog(); app.MapReferralReads();
            await app.StartAsync();
            var rider = await Seed(app, "rider");
            var other = await Seed(app, "rider");
            var control = await Seed(app, "control", "eng-01.listPromotions", "eng-01.createPromotion", "eng-01.updatePromotion");
            var restricted = await Seed(app, "control");
            // The writer works in the offer's city.
            var city = Guid.NewGuid();
            await using (var scope = app.Services.CreateAsyncScope())
                await Coverage.PromotionCityData.AssignAsync(scope.ServiceProvider.GetRequiredService<NuqlaDbContext>(), control.ActorId, city);
            using var client = app.GetTestClient();
            const string path = "/api/v1/promotions";
            const string key = "serial-catalog-replay-01";
            var now = DateTimeOffset.UtcNow;
            var input = new PromotionInput("SERIAL", "Offer", now.AddDays(-1), now.AddDays(1), true, "percentage", "all", city, 5000);
            using var anonymous = await Send(client, HttpMethod.Get, path, null);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            using var forbidden = await Send(client, HttpMethod.Post, path, restricted.AccessToken, input, key);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            var race = await Task.WhenAll(Send(client, HttpMethod.Post, path, control.AccessToken, input, key),
                Send(client, HttpMethod.Post, path, control.AccessToken, input, key));
            Promotion offer;
            try
            {
                offer = await Read<Promotion>(race[0]);
                Assert.Equal(offer, await Read<Promotion>(race[1]));
                Assert.Equal("\"1\"", race[0].Headers.ETag?.Tag);
            }
            finally { foreach (var response in race) response.Dispose(); }
            using var mismatch = await Send(client, HttpMethod.Post, path, control.AccessToken, input with { Title = "Changed" }, key);
            Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
            using var visible = await Send(client, HttpMethod.Get, path, rider.AccessToken);
            Assert.Equal(offer.Id, Assert.Single((await Read<PromotionPage>(visible)).Items).Id);
            using var disabled = await Send(client, HttpMethod.Put, path + "/" + offer.Id, control.AccessToken, input with { Enabled = false }, version: "\"1\"");
            Assert.Equal(2L, (await Read<Promotion>(disabled)).Version);
            using var stale = await Send(client, HttpMethod.Put, path + "/" + offer.Id, control.AccessToken, input, version: "\"1\"");
            Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
            using var hidden = await Send(client, HttpMethod.Get, path, rider.AccessToken);
            Assert.Empty((await Read<PromotionPage>(hidden)).Items);

            ReferralProfile profile;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var sp = scope.ServiceProvider;
                await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync("eng01:serial-referral", default);
                profile = await sp.GetRequiredService<ReferralProvisioningParticipant>().EnsureProfileAsync(rider.ActorId, default);
                await tx.CommitAsync(default);
            }
            using var referral = await Send(client, HttpMethod.Get, "/api/v1/referral", rider.AccessToken);
            Assert.Equal(profile.Code, (await Read<Referral>(referral)).Code);
            using var missing = await Send(client, HttpMethod.Get, "/api/v1/referral", other.AccessToken);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            using var denied = await Send(client, HttpMethod.Get, "/api/v1/referral", control.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

            await using var verify = new NuqlaDbContext(options.Options);
            Assert.Single(await verify.Set<VersionedPromotion>().AsNoTracking().ToListAsync());
            Assert.Single(await verify.Set<ReferralProfile>().AsNoTracking().ToListAsync());
            Assert.Single(await verify.IdempotencyRecords.AsNoTracking().Where(x => x.OperationId == "createPromotion").ToListAsync());
        }
        finally { if (created) await setup.Database.EnsureDeletedAsync(); }
    }

    [PostgresFact]
    public async Task QuoteIntegrityMigrationPreservesValidBindingsAndRejectsForgedAssociations()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var connection = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", connection.Database ?? "", StringComparison.Ordinal);
        connection.Database = "nuqla_eng_quote_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, connection.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        await using var setup = Context();
        var created = false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await setup.GetService<IMigrator>().MigrateAsync("20261213050822_PromotionStorage");
            var now = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var rider = Guid.NewGuid();
            var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
                100, 200, 60, 0, 30, 10000, 1250, now.AddMinutes(-1), true);
            FareQuote Quote() => FareCalculator.Issue(rider, Guid.NewGuid(), Guid.NewGuid(),
                tariff.ZoneId, tariff.CategoryId, 2, 1500, 90, false, tariff, now, TimeSpan.FromMinutes(5));
            var quote = Quote();
            var ordinary = Quote();
            var campaign = new VersionedPromotion(new PromotionTerms(Guid.NewGuid(), "SERIALFK", "Test",
                now.AddMinutes(-1), now.AddMinutes(10), true, DiscountKind.Percentage,
                PromotionEligibility.All, 1000, null, null, 3, null, Guid.NewGuid()));
            var binding = new QuotedCoupon(campaign.Id, 1, "SERIALFK", quote.Id, rider,
                quote.AmountMinorUnits, 49, quote.ExpiresAt);
            // The offer is written as the older server wrote it, before personal offers existed.
            await setup.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO promotions.catalog ("Id","Code","Title","ValidFrom","ValidTo","Enabled","Kind","Eligibility","BasisPoints","TotalQuota","Version")
                VALUES ({campaign.Id},{campaign.Code},{campaign.Title},{campaign.ValidFrom},{campaign.ValidTo},true,'Percentage','All',1000,3,1)
                """);
            setup.AddRange(tariff, quote, ordinary, binding);
            await setup.SaveChangesAsync();
            await DatabaseMigrator.MigrateAsync(setup);
            await DatabaseMigrator.MigrateAsync(setup);
            Assert.Empty(await setup.Database.GetPendingMigrationsAsync());
            await using (var db = Context())
            {
                var saved = await db.Set<QuotedCoupon>().SingleAsync();
                Assert.Equal(binding, saved);
                Assert.Equal(2, await db.Set<FareQuote>().CountAsync());
            }
            async Task Reject(object entity)
            {
                await using var db = Context();
                db.Add(entity);
                var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                Assert.Equal(PostgresErrorCodes.ForeignKeyViolation,
                    Assert.IsType<PostgresException>(error.InnerException).SqlState);
            }
            await Reject(binding with { QuoteId = ordinary.Id, RiderId = Guid.NewGuid() });
            await Reject(binding with { QuoteId = ordinary.Id, GrossFareMinor = ordinary.AmountMinorUnits + 1 });
            await Reject(binding with { QuoteId = Guid.NewGuid() });
            await Reject(new CouponRedemption(campaign.Id, 1, ordinary.Id, rider, Guid.NewGuid(),
                ordinary.AmountMinorUnits, 49, false, now));
            await Reject(new CouponRedemption(campaign.Id, 1, quote.Id, Guid.NewGuid(), Guid.NewGuid(),
                quote.AmountMinorUnits, 49, false, now));
            await using (var db = Context())
            {
                db.Add(new CouponRedemption(campaign.Id, 1, quote.Id, rider, Guid.NewGuid(),
                    quote.AmountMinorUnits, 49, false, now));
                await db.SaveChangesAsync();
            }
            await using var verify = Context();
            Assert.Null((await verify.Set<VersionedPromotion>().SingleAsync()).OwnerId);
            Assert.Single(await verify.Set<CouponRedemption>().ToListAsync());
            Assert.Single(await verify.Set<QuotedCoupon>().ToListAsync());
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

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method,
        string path, string? token, object? body = null, string? key = null, string? version = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (key is not null) request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        if (version is not null) request.Headers.TryAddWithoutValidation("If-Match", version);
        return await client.SendAsync(request);
    }

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return Wire.Decode<T>(await response.Content.ReadAsStringAsync());
    }
}
