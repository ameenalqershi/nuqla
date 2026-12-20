using System.Net.Http.Headers;
using System.Text;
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
using Nuqla.Api.Http;
using Nuqla.Api.Payments;
using Nuqla.Api.Profiles;
using Nuqla.Api.Trips;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;
using Nuqla.Infrastructure.Wallets;
using FareQuote = Nuqla.Domain.Pricing.FareQuote;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Money and payments through the real host: the wrong role, the missing permission, a malformed body
/// and an id that does not exist are refused, and a refused request leaves balances, lists and versions as they were.</summary>
public sealed class AMoneyCoverageTests
{
    [PostgresFact]
    public Task RefusedMoneyRequestsChangeNothing() => Run(unknownScopedIds: false);

    /// <summary>Settlements, approvals and rider account actions answer 403 to staff for any id their city does not
    /// hold, existing or not (PostgresResourceAuthorization finds no scope and refuses): staff learn nothing of
    /// records outside their reach, and an id that does not exist looks the same.</summary>
    [PostgresFact]
    public Task UnknownStaffScopedIdsRevealNothing() => Run(unknownScopedIds: true);

    private static async Task Run(bool unknownScopedIds)
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_cov_a_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero) };
        var city = global::RouteRegistrationTests.TestCity;
        string[] all = OperationAuthorization.AllControlPermissions();
        UserAccount Control(string name, params string[] permissions)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null); account.SetPermissions(permissions);
            return account;
        }
        UserAccount Person(string role, string name) { var a = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), role, clock.Now); a.UpdateProfile(name, null, null); return a; }
        var owner = Control("owner", all); var first = Control("first", all); var far = Control("far", all); var reader = Control("reader", "trp-01.getTrip");
        var rider = Person("rider", "راكب تجريبي"); var friend = Person("rider", "راكب ثان"); var captain = Person("captain", "كابتن تجريبي");
        var settings = global::RouteRegistrationTests.QualificationSettings();
        global::RouteRegistrationTests.EnableDocuments(settings); global::RouteRegistrationTests.EnableJoining(settings); global::RouteRegistrationTests.EnablePayments(settings);
        settings["Promotions:Enabled"] = "true"; settings["Promotions:MaximumUsesPerRider"] = "1"; settings["Promotions:InviteUrl"] = "https://api.example.test/invite/";
        var zone = Guid.NewGuid(); var trips = new List<Guid>();
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, first, far, reader, rider, friend, captain);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", all, clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 2)).Id;
                foreach (var (member, home) in new[] { (first, city), (reader, city), (far, Guid.NewGuid()) })
                    db.Add(new StaffAssignment(member.Id, role, home, member.FullName + "@example.test", owner.Id, clock.Now));
                db.Add(new CaptainRegistrationRecord(captain.Id, city, clock.Now));
                await using (var work = await new EfUnitOfWork(db).BeginAsync("coverage-a", default))
                {
                    new ZoneRepository(db).Add(new(zone, city, "حدة", [new(15.2, 44.1), new(15.2, 44.4), new(15.5, 44.4), new(15.5, 44.1)], true, 10_000, 1));
                    await work.CommitAsync(default);
                }
                var start = clock.Now.AddHours(-1);
                var tariff = new FareTariff(Guid.NewGuid(), zone, Guid.NewGuid(), 1, 100_000, 0, 0, 0, 0, 10_000, 1000, start, true);
                db.Add(tariff);
                for (var i = 0; i < 2; i++)
                {
                    var at = start.AddMinutes(i * 10); var id = Guid.NewGuid();
                    var quote = FareCalculator.Issue(rider.Id, Guid.NewGuid(), Guid.NewGuid(), zone, tariff.CategoryId, 4, 1500, 90, false, tariff, at, TimeSpan.FromMinutes(5));
                    quote.BindRouteEvidence(new(zone, 1, 10_000, zone, 1, 10_000, 1, 15.35, 44.2, 15.4, 44.3, at));
                    db.Add(new FareQuotePresentation(quote, new(new(quote.PickupId, "Pickup", "Pickup", 15.35, 44.2), new(quote.DestinationId, "Destination", "Destination", 15.4, 44.3), "اقتصادي", 35, 60)));
                    quote.MarkConsumed(id, at.AddSeconds(1));
                    var trip = TripLifecycle.CreateSearching(id, rider.Id, InitialCashPolicy.MethodId, quote);
                    trip.Assign(1, captain.Id, Guid.NewGuid(), at.AddSeconds(2)); trip.MarkArrived(2, captain.Id, at.AddSeconds(3)); trip.MarkStarted(3, captain.Id, at.AddSeconds(4));
                    trip.MarkCompleted(4, captain.Id, new(id, 4, Guid.NewGuid(), Guid.NewGuid(), 2500, 60, false, at.AddSeconds(94)), tariff, at.AddSeconds(94));
                    db.AddRange(quote, trip); trips.Add(id);
                }
                await db.SaveChangesAsync();
                // Duty writes its own history; this fixture adds one finished shift so earnings cover the period.
                await using var tx = await db.Database.BeginTransactionAsync();
                await db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role=replica");
                foreach (var (step, state, at) in new[] { (1L, "Online", start), (2L, "Offline", start.AddMinutes(5)) })
                {
                    DateTimeOffset? beat = state == "Offline" ? null : at; var baseline = step == 1;
                    await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO fleet.duty_observations (\"CaptainId\",\"Version\",\"State\",\"ObservedAt\",\"LastHeartbeat\",\"Baseline\") VALUES ({captain.Id},{step},{state},{at},{beat},{baseline})");
                }
                await tx.CommitAsync();
            }
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            settings["ConnectionStrings:Nuqla"] = cs.ConnectionString;
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddNuqla();
            Nuqla.Api.Fleet.FleetEndpoints.AddFleetCatalog(builder.Services);
            Nuqla.Api.Support.SupportServiceRegistration.AddSupportRepository(builder.Services);
            builder.Services.RemoveAll<TimeProvider>();
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddScoped<TripReadService>();
            builder.Services.AddScoped<WalletReadService>(); builder.Services.AddScoped<CashMethodCatalog>(); builder.Services.AddScoped<CashConfirmationService>();
            var composition = CashCycleComposition.Configure(builder);
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
            composition.Map(app); Nuqla.Api.Wallets.WalletEndpoints.MapWalletReads(app); app.MapCashPaymentMethods();
            app.MapProfiles(); app.MapTripRead(); app.MapCashConfirmation();
            await app.StartAsync();
            var tokens = new Dictionary<Guid, string>();
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>(); var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
                foreach (var person in await db.Set<UserAccount>().ToListAsync()) tokens[person.Id] = sessions.Create(person).AccessToken;
                await db.SaveChangesAsync();
            }
            using var client = app.GetTestClient();
            var wire = WireValidator.FromEmbeddedContract();
            async Task<HttpResponseMessage> Send(UserAccount? who, HttpMethod method, string path, string? json = null, long? version = null)
            {
                using var request = new HttpRequestMessage(method, "/api/v1/" + path);
                if (who is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens[who.Id]);
                if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
                if (version is { } v) request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
                if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                return await client.SendAsync(request);
            }
            // Every mismatch is collected, so one run names all of them.
            var wrong = new List<string>();
            async Task<string> Expect(int status, UserAccount? who, HttpMethod method, string path, string? json = null, long? version = null)
            {
                using var response = await Send(who, method, path, json, version); var text = await response.Content.ReadAsStringAsync();
                if ((int)response.StatusCode != status) wrong.Add($"{method} {path} {json}: expected {status}, got {(int)response.StatusCode} {text}");
                return text;
            }
            async Task<string> Read(UserAccount who, string path) => await Expect(200, who, HttpMethod.Get, path);
            async Task<T> Ok<T>(UserAccount who, HttpMethod method, string path, string? json = null, long? version = null)
            {
                using var response = await Send(who, method, path, json, version); var text = await response.Content.ReadAsStringAsync();
                Assert.True(response.IsSuccessStatusCode, $"{method} {path}: {(int)response.StatusCode} {text}");
                return wire.Decode<T>(text);
            }
            void Same(string before, string after, string what) { if (before != after) wrong.Add($"{what} changed: {before} -> {after}"); }
            string Yer(long rials) => $"{{\"minorUnits\":{rials * 100},\"currency\":\"YER\"}}";
            var get = HttpMethod.Get; var post = HttpMethod.Post; var put = HttpMethod.Put; var delete = HttpMethod.Delete;
            var none = Guid.NewGuid();
            var jawali = (await Ok<RiderPaymentProviderPage>(rider, get, "payment-providers/available")).Items[0].Id;

            // What is there before any refused request; each is read again at the end.
            var riderWallet = await Read(rider, "wallet"); var captainWallet = await Read(captain, "wallet");
            var riderPayments = await Read(rider, "payments"); var staffPayments = await Read(first, "payments?limit=50");
            var refunds = await Read(first, "refunds"); var withdrawals = await Read(first, "withdrawals");
            var payoutMethods = await Read(captain, "payout-methods"); var expenses = await Read(captain, "expenses");
            var provider = await Read(first, $"payment-providers/{jawali}");
            var riderProfile = await Read(first, $"riders/{rider.Id}");

            // A captain's earnings, read by the captain only: the cash trip they confirmed, nothing else.
            await Ok<TripCashConfirmation>(captain, post, $"trips/{trips[0]}/cash-confirmation", version: 5);
            clock.Now = clock.Now.AddMinutes(1); captainWallet = await Read(captain, "wallet");
            var earnings = await Ok<Earnings>(captain, get, "earnings");
            Assert.Equal((1, 100_000L, 10_000L, 90_000L), (earnings.Trips, earnings.Gross.MinorUnits, earnings.Commission.MinorUnits, earnings.Net.MinorUnits));
            await Expect(400, captain, get, $"earnings?from={Uri.EscapeDataString(clock.Now.AddHours(-1).ToString("O"))}");
            foreach (var who in new[] { rider, first })
            {
                await Expect(403, who, get, "earnings");
                await Expect(403, who, get, "expenses/summary");
            }

            // The rider's money operations are closed to a captain and to staff, and move nothing.
            foreach (var who in new[] { captain, first })
            {
                await Expect(403, who, post, "payments", $"{{\"tripId\":\"{trips[0]}\",\"paymentMethodId\":\"{PaymentSettlement.WalletProvider}\",\"amount\":{Yer(1000)}}}");
                await Expect(403, who, post, "tips", $"{{\"tripId\":\"{trips[0]}\",\"amount\":{Yer(50)}}}");
                await Expect(403, who, post, "wallet/top-up-quotes", $"{{\"amount\":{Yer(5000)},\"paymentMethodId\":\"{jawali}\"}}");
                await Expect(403, who, post, "wallet/top-ups", $"{{\"quoteId\":\"{none}\"}}");
                await Expect(403, who, post, "wallet/transfer-quotes", $"{{\"recipientPhone\":\"{friend.Phone}\",\"amount\":{Yer(100)}}}");
                await Expect(403, who, post, "wallet/transfers", $"{{\"quoteId\":\"{none}\"}}");
            }
            await Expect(403, first, get, "payment-providers/available");

            // The rider's money operations refuse a malformed body.
            await Expect(400, rider, post, "payments", $"{{\"tripId\":\"not-a-trip\",\"paymentMethodId\":\"{PaymentSettlement.WalletProvider}\",\"amount\":{Yer(1000)}}}");
            await Expect(400, rider, post, "payments", $"{{\"tripId\":\"{trips[0]}\",\"paymentMethodId\":\"{PaymentSettlement.WalletProvider}\"}}");
            await Expect(400, rider, post, "tips", $"{{\"tripId\":\"{trips[0]}\",\"amount\":{{\"minorUnits\":5000,\"currency\":\"yer\"}}}}");
            await Expect(400, rider, post, "tips", $"{{\"tripId\":\"{trips[0]}\",\"amount\":{Yer(-50)}}}");
            await Expect(400, rider, post, "wallet/top-up-quotes", $"{{\"amount\":{Yer(5000)}}}");
            await Expect(400, rider, post, "wallet/top-ups", "{}");
            await Expect(400, rider, post, "wallet/top-ups", "{\"quoteId\":12}");
            await Expect(400, rider, post, "wallet/transfer-quotes", $"{{\"recipientPhone\":\"0777\",\"amount\":{Yer(100)}}}");
            await Expect(400, rider, post, "wallet/transfer-quotes", $"{{\"recipientPhone\":\"{friend.Phone}\",\"amount\":{Yer(-100)}}}");
            await Expect(400, rider, post, "wallet/transfers", "{\"quoteId\":\"x\"}");
            await Expect(400, rider, post, "coupons/check", "{}");
            await Expect(400, rider, post, "coupons/check", $"{{\"code\":\"{new string('A', 300)}\"}}");
            await Expect(400, rider, post, "referral/redemptions", "{}");
            await Expect(400, rider, post, "referral/redemptions", "{\"code\":42}");

            // The captain's money operations are closed to a rider and to staff.
            var payout = $"{{\"providerId\":\"{jawali}\",\"accountPhone\":\"+967771234567\"}}";
            foreach (var who in new[] { rider, first })
            {
                await Expect(403, who, post, "payout-methods", payout);
                await Expect(403, who, post, "withdrawals", $"{{\"amount\":{Yer(100)},\"payoutMethodId\":\"{none}\"}}");
                await Expect(403, who, delete, $"expenses/{none}");
                await Expect(403, who, post, $"offers/{none}/accept", version: 1);
                await Expect(403, who, post, $"offers/{none}/reject", "{\"reasonCode\":\"too_far\"}", 1);
            }
            await Expect(403, rider, get, $"withdrawals/{none}");
            await Expect(403, rider, get, "withdrawals"); await Expect(403, rider, get, "settlements");

            // ... refuse a malformed body, and an id that is not there.
            await Expect(400, captain, post, "payout-methods", $"{{\"providerId\":\"{jawali}\"}}");
            await Expect(400, captain, post, "payout-methods", $"{{\"providerId\":\"{jawali}\",\"accountPhone\":\"777\"}}");
            await Expect(400, captain, post, "withdrawals", $"{{\"amount\":{Yer(100)}}}");
            await Expect(400, captain, post, "withdrawals", $"{{\"amount\":{Yer(-100)},\"payoutMethodId\":\"{none}\"}}");
            await Expect(400, captain, post, "expenses", $"{{\"amount\":{Yer(100)},\"incurredAt\":\"{clock.Now.AddMinutes(-5):O}\"}}");
            await Expect(400, captain, post, "expenses", $"{{\"amount\":{Yer(-100)},\"category\":\"fuel\",\"incurredAt\":\"{clock.Now.AddMinutes(-5):O}\"}}");
            await Expect(400, captain, post, $"offers/{none}/reject", "{}", 1);
            await Expect(400, captain, put, $"payout-methods/{none}", $"{{\"providerId\":\"{jawali}\",\"accountPhone\":\"not-a-phone\"}}", 1);
            await Expect(404, captain, put, $"payout-methods/{none}", payout, 1);
            await Expect(404, captain, delete, $"expenses/{none}");
            await Expect(404, captain, post, $"offers/{none}/accept", version: 1);
            await Expect(404, captain, post, $"offers/{none}/reject", "{\"reasonCode\":\"too_far\"}", 1);
            await Expect(404, captain, get, $"withdrawals/{none}");
            await Expect(404, captain, get, $"settlements/{none}");

            // Staff without the permission, and riders or captains, read and decide nothing.
            foreach (var who in new[] { reader, rider, captain })
            {
                await Expect(403, who, get, "payments/summary");
                await Expect(403, who, get, "reconciliations");
                await Expect(403, who, get, "refunds");
                await Expect(403, who, get, $"riders/{rider.Id}");
                await Expect(403, who, post, $"refunds/{none}/decision", "{\"decision\":\"approve\"}", 1);
                await Expect(403, who, post, $"withdrawals/{none}/decision", "{\"decision\":\"approve\"}", 1);
                await Expect(403, who, post, $"fraud-reviews/{none}/decision", "{\"decision\":\"approve\"}", 1);
                await Expect(403, who, put, $"payment-providers/{jawali}", "{\"enabled\":false,\"mode\":\"sandbox\"}", 1);
                await Expect(403, who, put, $"promotions/{none}", null, 1);
            }
            foreach (var who in new[] { reader, captain })
            {
                await Expect(403, who, get, "payments"); await Expect(403, who, get, "promotions");
                await Expect(403, who, get, $"payments/{none}"); await Expect(403, who, get, $"payments/{none}/receipt");
            }
            await Expect(403, reader, get, "settlements"); await Expect(403, reader, get, "withdrawals"); await Expect(403, reader, get, $"withdrawals/{none}");

            // Ids that are not there.
            foreach (var path in new[] { "fraud-reviews", "payment-providers", "reconciliations", "riders", "withdrawals", "payments" })
                await Expect(404, first, get, $"{path}/{none}");
            if (unknownScopedIds)
            {
                await Expect(403, first, get, $"approvals/{none}"); await Expect(403, first, get, $"settlements/{none}");
                await Expect(403, first, post, $"riders/{none}/account-actions", "{\"action\":\"suspend\",\"reasonCode\":\"misconduct\"}", 1);
                await Expect(403, first, post, $"approvals/{none}/decision", $"{{\"decision\":\"approve\",\"commandDigest\":\"{new string('0', 64)}\"}}", 1);
                await Expect(403, first, post, $"settlements/{none}/decision", "{\"decision\":\"approve\",\"externalReference\":\"TRX-1\",\"collectionMethod\":\"transfer\"}", 1);
                await Expect(403, first, post, $"settlements/{none}/approval-requests", "{\"decision\":\"approve\"}", 1);
            }
            await Expect(404, first, get, $"riders/{none}/wallet"); await Expect(404, first, get, $"payments/{none}/receipt");
            await Expect(404, rider, get, $"payments/{none}"); await Expect(404, rider, get, $"payments/{none}/receipt");
            foreach (var path in new[] { "fraud-reviews", "reconciliations", "refunds", "withdrawals" })
                await Expect(404, first, post, $"{path}/{none}/decision", "{\"decision\":\"approve\"}", 1);
            await Expect(404, first, put, $"payment-providers/{none}", "{\"enabled\":false,\"mode\":\"sandbox\"}", 1);

            // Staff decisions refuse a malformed body.
            await Expect(400, first, post, $"riders/{rider.Id}/account-actions", "{\"action\":\"explode\",\"reasonCode\":\"misconduct\"}", 1);
            await Expect(400, first, post, $"riders/{rider.Id}/account-actions", "{\"action\":\"suspend\"}", 1);
            await Expect(400, first, post, $"approvals/{none}/decision", "{\"decision\":\"approve\",\"commandDigest\":\"short\"}", 1);
            foreach (var path in new[] { "fraud-reviews", "reconciliations", "refunds", "withdrawals" })
                await Expect(400, first, post, $"{path}/{none}/decision", "{\"decision\":\"maybe\"}", 1);
            await Expect(400, first, post, $"settlements/{none}/decision", "{\"decision\":\"approve\",\"collectionMethod\":\"pigeon\"}", 1);
            await Expect(400, first, post, $"settlements/{none}/approval-requests", "{}", 1);
            await Expect(400, first, put, $"payment-providers/{jawali}", "{\"enabled\":false,\"mode\":\"live\"}", 1);
            await Expect(400, first, put, $"payment-providers/{jawali}", "{\"mode\":\"sandbox\"}", 1);
            await Expect(400, first, post, "refunds", "{}");
            await Expect(400, first, post, "refunds", $"{{\"paymentId\":\"{none}\",\"amount\":{Yer(100)},\"reasonCode\":\"wrong_amount\",\"refundMethod\":\"cash\"}}");

            // Promotions: written by staff with the permission only, malformed ones refused.
            string Promotion(string code, string kind = "percentage") =>
                $"{{\"code\":\"{code}\",\"title\":\"عرض تجريبي\",\"validFrom\":\"{clock.Now.AddDays(-1):O}\",\"validTo\":\"{clock.Now.AddDays(10):O}\",\"enabled\":true,\"discountKind\":\"{kind}\",\"eligibility\":\"all\",\"cityId\":\"{(global::RouteRegistrationTests.TestCity)}\",\"discountBasisPoints\":1000}}";
            var promotions = await Read(first, "promotions");
            await Expect(400, first, post, "promotions", Promotion("BAD1", "bogus"));
            await Expect(400, first, post, "promotions", "{\"code\":\"BAD2\"}");
            Same(promotions, await Read(first, "promotions"), "promotions after malformed creation");
            var made = await Ok<Promotion>(first, post, "promotions", Promotion("COVA10"));
            var stored = await Read(first, "promotions");
            await Expect(400, first, put, $"promotions/{made.Id}", Promotion("COVA10", "bogus"), made.Version);
            await Expect(404, first, put, $"promotions/{none}", Promotion("COVA11"), 1);
            foreach (var who in new[] { reader, rider, captain })
                await Expect(403, who, put, $"promotions/{made.Id}", Promotion("COVA12"), made.Version);
            Same(stored, await Read(first, "promotions"), "promotions after refused update");

            // Nothing that was refused moved money, created a row, or changed a version.
            Same(riderWallet, await Read(rider, "wallet"), "rider wallet"); Same(captainWallet, await Read(captain, "wallet"), "captain wallet");
            Same(riderPayments, await Read(rider, "payments"), "rider payments"); Same(staffPayments, await Read(first, "payments?limit=50"), "staff payments");
            Same(refunds, await Read(first, "refunds"), "refunds"); Same(withdrawals, await Read(first, "withdrawals"), "withdrawals");
            Same(payoutMethods, await Read(captain, "payout-methods"), "payout methods"); Same(expenses, await Read(captain, "expenses"), "expenses");
            Same(provider, await Read(first, $"payment-providers/{jawali}"), "payment provider");
            Same(riderProfile, await Read(first, $"riders/{rider.Id}"), "rider profile");
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
            await app.StopAsync();
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var db = Context(); await db.Database.EnsureDeletedAsync(); }
    }
}
