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
using Nuqla.Api.Http;
using Nuqla.Api.Trips;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Finance;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.IntegrationTests.Trips;

/// <summary>The money of a cash trip through the real host: what the captain reads and records, and a
/// settlement that one member of staff proposes, another approves, and that is then paid.</summary>
public sealed class CashFinanceHttpTests
{
    private const string NoKey = "(none)";
    private static Money Minor(long value) => new(value, "YER");

    [PostgresFact]
    public async Task TheMoneyOfACashTripIsReadRecordedApprovedAndPaid()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_finance_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero) };
        var city = global::RouteRegistrationTests.TestCity; var elsewhere = Guid.NewGuid();
        var all = OperationAuthorization.AllControlPermissions();
        UserAccount Control(string name, params string[] permissions)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null); account.SetPermissions(permissions);
            return account;
        }
        UserAccount Person(string role, string name)
        {
            var account = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), role, clock.Now);
            account.UpdateProfile(name, null, null);
            return account;
        }
        var owner = Control("owner", all); var first = Control("first", all); var second = Control("second", all);
        var far = Control("far", all); var reader = Control("reader", "trp-01.getTrip");
        var rider = Person("rider", "راكب"); var captain = Person("captain", "كابتن"); var other = Person("captain", "كابتن آخر");
        var settings = global::RouteRegistrationTests.QualificationSettings();
        global::RouteRegistrationTests.EnableDocuments(settings); global::RouteRegistrationTests.EnableJoining(settings);
        settings["CashCycle:Cities:1:Id"] = elsewhere.ToString(); settings["CashCycle:Cities:1:Name"] = "عدن";
        settings["ConnectionStrings:Nuqla"] = cs.ConnectionString;
        var trips = new List<Guid>(); var began = clock.Now.AddHours(-1);
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, first, second, far, reader, rider, captain, other);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", all, clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 2)).Id;
                foreach (var (member, home) in new[] { (first, city), (second, city), (reader, city), (far, elsewhere) })
                    db.Add(new StaffAssignment(member.Id, role, home, member.FullName + "@example.test", owner.Id, clock.Now));
                db.AddRange(new CaptainRegistrationRecord(captain.Id, city, clock.Now), new CaptainRegistrationRecord(other.Id, city, clock.Now));
                var zone = Guid.NewGuid();
                await using (var unit = await new EfUnitOfWork(db).BeginAsync("finance-test", default))
                {
                    new ZoneRepository(db).Add(new(zone, city, "حدة", [new(15.2, 44.1), new(15.2, 44.4), new(15.5, 44.4), new(15.5, 44.1)], true, 10_000, 1));
                    await unit.CommitAsync(default);
                }
                // 1,000 rials a trip and a tenth of it for the company.
                var tariff = new FareTariff(Guid.NewGuid(), zone, Guid.NewGuid(), 1, 100_000, 0, 0, 0, 0, 10_000, 1000, began, true);
                db.Add(tariff);
                for (var i = 0; i < 3; i++)
                {
                    var at = began.AddMinutes(i * 10); var id = Guid.NewGuid();
                    var quote = FareCalculator.Issue(rider.Id, Guid.NewGuid(), Guid.NewGuid(), zone, tariff.CategoryId, 4, 1500, 90, false, tariff, at, TimeSpan.FromMinutes(5));
                    quote.BindRouteEvidence(new(zone, 1, 10_000, zone, 1, 10_000, 1, 15.35, 44.2, 15.4, 44.3, at));
                    db.Add(new FareQuotePresentation(quote, new(new(quote.PickupId, "Pickup", "Pickup", 15.35, 44.2), new(quote.DestinationId, "Destination", "Destination", 15.4, 44.3), "اقتصادي", 35, 60)));
                    quote.MarkConsumed(id, at.AddSeconds(1));
                    var trip = TripLifecycle.CreateSearching(id, rider.Id, InitialCashPolicy.MethodId, quote);
                    trip.Assign(1, captain.Id, Guid.NewGuid(), at.AddSeconds(2)); trip.MarkArrived(2, captain.Id, at.AddSeconds(3)); trip.MarkStarted(3, captain.Id, at.AddSeconds(4));
                    // The last one is still running.
                    if (i < 2) trip.MarkCompleted(4, captain.Id, new(id, 4, Guid.NewGuid(), Guid.NewGuid(), 2500, 60, false, at.AddSeconds(94)), tariff, at.AddSeconds(94));
                    db.AddRange(quote, trip); trips.Add(id);
                }
                await db.SaveChangesAsync();
            }
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddNuqla();
            Nuqla.Api.Fleet.FleetEndpoints.AddFleetCatalog(builder.Services);
            Nuqla.Api.Support.SupportServiceRegistration.AddSupportRepository(builder.Services);
            builder.Services.RemoveAll<TimeProvider>();
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddScoped<TripReadService>(); builder.Services.AddScoped<CashConfirmationService>();
            var composition = CashCycleComposition.Configure(builder);
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
            composition.Map(app); app.MapCashConfirmation();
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
            async Task<HttpResponseMessage> Send(UserAccount? who, HttpMethod method, string path, object? body = null, long? version = null, string? key = null)
            {
                using var request = new HttpRequestMessage(method, "/api/v1/" + path);
                if (who is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens[who.Id]);
                if (method != HttpMethod.Get && key != NoKey) request.Headers.TryAddWithoutValidation("Idempotency-Key", key ?? Guid.NewGuid().ToString("N"));
                if (version is { } v) request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
                if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
                return await client.SendAsync(request);
            }
            async Task<T> Ok<T>(Task<HttpResponseMessage> pending)
            {
                using var response = await pending; var text = await response.Content.ReadAsStringAsync();
                Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
                return wire.Decode<T>(text);
            }
            async Task Refused(int status, Task<HttpResponseMessage> pending, string? code = null)
            {
                using var response = await pending; var text = await response.Content.ReadAsStringAsync();
                Assert.True(status == (int)response.StatusCode, $"{status} != {(int)response.StatusCode} {text}");
                if (code is not null) Assert.Contains($"\"{code}\"", text);
            }
            Task<T> Get<T>(UserAccount who, string path) => Ok<T>(Send(who, HttpMethod.Get, path));
            Task<T> Post<T>(UserAccount who, string path, object body, long? version = null, string? key = null) => Ok<T>(Send(who, HttpMethod.Post, path, body, version, key));
            async Task<int> Audited(string action, Guid resource, Guid actor)
            {
                await using var db = Context();
                var rows = await db.Set<AuditEntry>().Where(a => a.Action == action && a.ResourceId == resource).ToListAsync();
                Assert.All(rows, a => Assert.Equal(actor, a.ActorId));
                return rows.Count;
            }

            // Nobody reads any of it without signing in.
            foreach (var path in new[] { "expenses", "expenses/summary", "captains/me/performance", "captains/me/last-shift", $"trips/{trips[0]}/financial-summary", "settlements", "approvals", "dashboard/financial" })
                await Refused(401, Send(null, HttpMethod.Get, path));

            // One trip's money: the captain who drove it and the staff of its city, and only once it ended.
            await Ok<TripCashConfirmation>(Send(captain, HttpMethod.Post, $"trips/{trips[0]}/cash-confirmation", null, 5));
            var money = await Get<TripFinancialSummary>(captain, $"trips/{trips[0]}/financial-summary");
            Assert.Equal((trips[0], Minor(100_000), Minor(10_000), Minor(90_000), Minor(100_000), 2500L, 60),
                (money.TripId, money.Fare, money.Commission, money.NetEarnings, money.CashCollected, money.DistanceMeters, money.DurationSeconds));
            Assert.Equal(Minor(0), (await Get<TripFinancialSummary>(captain, $"trips/{trips[1]}/financial-summary")).CashCollected);
            Assert.Equal(money, await Get<TripFinancialSummary>(first, $"trips/{trips[0]}/financial-summary"));
            await Refused(409, Send(captain, HttpMethod.Get, $"trips/{trips[2]}/financial-summary"));
            await Refused(404, Send(other, HttpMethod.Get, $"trips/{trips[0]}/financial-summary"));
            await Refused(403, Send(rider, HttpMethod.Get, $"trips/{trips[0]}/financial-summary"));
            await Refused(403, Send(reader, HttpMethod.Get, $"trips/{trips[0]}/financial-summary"));
            await Refused(403, Send(far, HttpMethod.Get, $"trips/{trips[0]}/financial-summary"));

            // Expenses belong to one captain, are kept once per key, and lower only that captain's own net.
            var fuel = new ExpenseInput(Minor(30_000), "fuel", clock.Now.AddMinutes(-20), " محطة "); var key = Guid.NewGuid().ToString("N");
            var expense = await Post<Expense>(captain, "expenses", fuel, key: key);
            Assert.Equal((Minor(30_000), "fuel", "محطة"), (expense.Amount, expense.Category, expense.Notes));
            Assert.Equal(expense.Id, (await Post<Expense>(captain, "expenses", fuel, key: key)).Id);
            await Refused(409, Send(captain, HttpMethod.Post, "expenses", fuel with { Amount = Minor(1) }, key: key));
            await Refused(400, Send(captain, HttpMethod.Post, "expenses", fuel with { Category = "gift" }));
            await Refused(400, Send(captain, HttpMethod.Post, "expenses", fuel with { IncurredAt = clock.Now.AddDays(1) }));
            await Refused(403, Send(rider, HttpMethod.Post, "expenses", fuel));
            await Refused(403, Send(first, HttpMethod.Get, "expenses"));
            var wash = await Post<Expense>(captain, "expenses", new ExpenseInput(Minor(5_000), "cleaning", clock.Now.AddMinutes(-10)));
            var page = await Get<ExpensePage>(captain, "expenses?limit=1");
            Assert.Equal(wash.Id, Assert.Single(page.Items).Id);
            page = await Get<ExpensePage>(captain, "expenses?limit=1&cursor=" + page.NextCursor);
            Assert.Equal(expense.Id, Assert.Single(page.Items).Id); Assert.Null(page.NextCursor);
            Assert.Empty((await Get<ExpensePage>(other, "expenses")).Items);
            await Refused(400, Send(other, HttpMethod.Get, "expenses?cursor=" + expense.Id.ToString("N")));
            var spent = await Get<ExpenseSummary>(captain, "expenses/summary");
            Assert.Equal((Minor(35_000), Minor(55_000)), (spent.TotalExpenses, spent.NetAfterExpenses));
            await Refused(404, Send(other, HttpMethod.Delete, "expenses/" + expense.Id));
            using (var gone = await Send(captain, HttpMethod.Delete, "expenses/" + expense.Id)) Assert.Equal(204, (int)gone.StatusCode);
            await Refused(404, Send(captain, HttpMethod.Delete, "expenses/" + expense.Id));
            Assert.Equal(Minor(85_000), (await Get<ExpenseSummary>(captain, "expenses/summary")).NetAfterExpenses);

            // The captain's own work. A shift is shown only after it ended.
            var work = await Get<CaptainPerformance>(captain, "captains/me/performance");
            Assert.Equal((2, Minor(180_000), 7), (work.TodayTrips, work.TodayNet, work.Daily.Count));
            Assert.Equal((0, 0), ((await Get<CaptainPerformance>(other, "captains/me/performance")).TodayTrips, (await Get<ExpensePage>(other, "expenses")).Items.Count));
            await Refused(403, Send(rider, HttpMethod.Get, "captains/me/performance"));
            await Refused(403, Send(first, HttpMethod.Get, "captains/me/last-shift"));
            await Refused(404, Send(captain, HttpMethod.Get, "captains/me/last-shift"));
            await using (var db = Context())
            {
                // Duty writes its own history; this fixture adds one finished shift to it.
                await using var tx = await db.Database.BeginTransactionAsync();
                await db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role=replica");
                foreach (var (step, state, at) in new[] { (1L, "Online", began), (2L, "Offline", began.AddMinutes(5)) })
                {
                    DateTimeOffset? beat = state == "Offline" ? null : at; var baseline = step == 1;
                    await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO fleet.duty_observations (\"CaptainId\",\"Version\",\"State\",\"ObservedAt\",\"LastHeartbeat\",\"Baseline\") VALUES ({captain.Id},{step},{state},{at},{beat},{baseline})");
                }
                await tx.CommitAsync();
            }
            var shift = await Get<ShiftSummary>(captain, "captains/me/last-shift");
            // The first trip ended inside it; presence is proven for one minute after the only heartbeat.
            Assert.Equal((1, 1, Minor(90_000), began, began.AddMinutes(5)), (shift.TripCount, shift.OnlineMinutes, shift.Earnings, shift.From, shift.To));
            await Refused(404, Send(other, HttpMethod.Get, "captains/me/last-shift"));

            // The closed period becomes one settlement of the confirmed trip.
            clock.Now = clock.Now.AddMinutes(1);
            Settlement draft;
            await using (var scope = app.Services.CreateAsyncScope())
                draft = await scope.ServiceProvider.GetRequiredService<CashSettlementDraftService>().PrepareAsync(captain.Id, began, clock.Now, default);
            var one = "settlements/" + draft.Id;
            Assert.Equal((draft.Id, "pending", Minor(10_000)), (await Get<Settlement>(captain, one)) is var mine ? (mine.Id, mine.Status, mine.Commission) : default);
            Assert.Equal(draft.Id, (await Get<Settlement>(first, one)).Id);
            await Refused(404, Send(other, HttpMethod.Get, one));
            await Refused(403, Send(rider, HttpMethod.Get, one));
            await Refused(403, Send(reader, HttpMethod.Get, one));
            await Refused(403, Send(far, HttpMethod.Get, one));
            Assert.Empty((await Get<SettlementPage>(far, "settlements")).Items);

            // Proposing an approval needs the permission, the city and the version that was read.
            var ask = one + "/approval-requests"; var approve = new SettlementDecision("approve");
            await Refused(403, Send(captain, HttpMethod.Post, ask, approve, 1));
            await Refused(403, Send(reader, HttpMethod.Post, ask, approve, 1));
            await Refused(403, Send(far, HttpMethod.Post, ask, approve, 1));
            await Refused(412, Send(first, HttpMethod.Post, ask, approve, 2));
            await Refused(400, Send(first, HttpMethod.Post, ask, new SettlementDecision("reject"), 1));
            var expired = await Post<Approval>(first, ask, approve, 1);
            await Refused(409, Send(second, HttpMethod.Post, ask, approve, 1));
            clock.Now = clock.Now.AddMinutes(3);
            ApprovalConfirmation Answer(string decision, Approval a) => new(decision, a.CommandDigest);
            string Decide(Approval a) => $"approvals/{a.Id}/decision";
            await Refused(409, Send(second, HttpMethod.Post, Decide(expired), Answer("approve", expired), 1), "approval_expired");

            // A refusal leaves the settlement as it was, and it may be proposed again.
            key = Guid.NewGuid().ToString("N");
            var refused = await Post<Approval>(first, ask, approve, 1, key);
            Assert.Equal(refused, await Post<Approval>(first, ask, approve, 1, key));
            Assert.Equal((first.Id, "pending", Minor(10_000)), (refused.RequesterId, refused.Status, refused.Amount));
            Assert.Equal("rejected", (await Post<Approval>(second, Decide(refused), Answer("reject", refused), 1)).Status);
            Assert.Equal((1, "pending"), (await Audited("settlement.reject", draft.Id, second.Id), (await Get<Settlement>(captain, one)).Status));

            // Another person approves exactly what was proposed. Two answers at once count as one.
            var proposal = await Post<Approval>(first, ask, approve, 1);
            await Refused(403, Send(first, HttpMethod.Post, Decide(proposal), Answer("approve", proposal), 1), "self_approval_forbidden");
            await Refused(403, Send(reader, HttpMethod.Post, Decide(proposal), Answer("approve", proposal), 1));
            await Refused(403, Send(far, HttpMethod.Post, Decide(proposal), Answer("approve", proposal), 1));
            await Refused(403, Send(captain, HttpMethod.Post, Decide(proposal), Answer("approve", proposal), 1));
            await Refused(409, Send(second, HttpMethod.Post, Decide(proposal), new ApprovalConfirmation("approve", new string('0', 64)), 1), "command_digest_mismatch");
            await Refused(403, Send(far, HttpMethod.Get, "approvals/" + proposal.Id));
            // No app reads approvals yet: whoever may not decide them may not read them either.
            foreach (var outsider in new[] { reader, captain })
            {
                await Refused(403, Send(outsider, HttpMethod.Get, "approvals/" + proposal.Id));
                await Refused(403, Send(outsider, HttpMethod.Get, "approvals"));
            }
            Assert.DoesNotContain((await Get<ApprovalPage>(far, "approvals")).Items, a => a.Id == proposal.Id);
            Assert.Contains((await Get<ApprovalPage>(second, "approvals")).Items, a => a == proposal);
            var pay = new SettlementDecision("approve", ExternalReference: "TRX-90017", CollectionMethod: "transfer");
            await Refused(409, Send(first, HttpMethod.Post, one + "/decision", pay, 1));
            var answers = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Send(second, HttpMethod.Post, Decide(proposal), Answer("approve", proposal), 1)));
            Assert.Equal([200, 409], answers.Select(a => (int)a.StatusCode).Order());
            foreach (var answer in answers) answer.Dispose();
            Assert.Equal("approved", (await Get<Approval>(second, "approvals/" + proposal.Id)).Status);
            Assert.Equal(1, await Audited("settlement.approve", draft.Id, second.Id));
            var board = await Get<FinancialDashboard>(first, "dashboard/financial");
            Assert.Equal((Minor(10_000), Minor(0)), (board.PendingSettlement, board.PaidSettlement));

            // The captain's payment is recorded once, under the name of whoever recorded it.
            await Refused(403, Send(captain, HttpMethod.Post, one + "/decision", pay, 2));
            await Refused(403, Send(far, HttpMethod.Post, one + "/decision", pay, 2));
            // Without a valid key nothing is recorded.
            foreach (var bad in new[] { NoKey, "", "   ", "short-key", "a key with spaces in it", new string('k', 129) })
                await Refused(400, Send(first, HttpMethod.Post, one + "/decision", pay, 2, bad), "validation_failed");
            Assert.Equal("approved", (await Get<Settlement>(captain, one)).Status);
            Assert.Equal(0, await Audited("settlement.collect", draft.Id, first.Id));
            // The same request sent at once, as a phone repeats it when the network drops: one payment, one answer.
            var payKey = Guid.NewGuid().ToString("N");
            var paid = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Post<Settlement>(first, one + "/decision", pay, 2, payKey)));
            Assert.All(paid, p => Assert.Equal(paid[0], p));
            Assert.Equal(("paid", 3L), (paid[0].Status, paid[0].Version));
            Assert.Equal(paid[0], await Post<Settlement>(first, one + "/decision", pay, 2, payKey));
            await Refused(409, Send(first, HttpMethod.Post, one + "/decision", pay with { ExternalReference = "TRX-90018" }, 2, payKey), "idempotency_conflict");
            await Refused(409, Send(first, HttpMethod.Post, one + "/decision", pay with { CollectionMethod = "office" }, 2, payKey), "idempotency_conflict");
            // Someone who may not record it learns nothing from the key.
            await Refused(403, Send(far, HttpMethod.Post, one + "/decision", pay, 2, payKey));
            // A new key for the same payment, pressed again later, records nothing more.
            Assert.Equal("paid", (await Post<Settlement>(first, one + "/decision", pay, 2)).Status);
            Assert.Equal(1, await Audited("settlement.collect", draft.Id, first.Id));
            await using (var db = Context())
            {
                Assert.Single(await db.Set<CashRemittance>().Where(r => r.SettlementId == draft.Id).ToListAsync());
                Assert.Single(await db.IdempotencyRecords.Where(r => r.OperationId == "decideSettlement").ToListAsync());
            }
            Assert.Equal(("paid", "TRX-90017"), (await Get<Settlement>(captain, one)) is var settled ? (settled.Status, settled.ExternalReference) : default);

            // The dashboard shows the city's own money, and the other city none of it.
            board = await Get<FinancialDashboard>(first, "dashboard/financial");
            Assert.Equal((Minor(100_000), Minor(10_000), Minor(100_000), Minor(0), 10_000, 0), (board.Revenue, board.Commission, board.Cash, board.Electronic, board.CashBasisPoints, board.ElectronicBasisPoints));
            Assert.Equal((Minor(0), Minor(10_000), 7, 0), (board.PendingSettlement, board.PaidSettlement, board.Daily.Count, board.ReconciliationMismatchCount));
            var away = await Get<FinancialDashboard>(far, "dashboard/financial");
            Assert.Equal((Minor(0), Minor(0)), (away.Revenue, away.PaidSettlement));
            await Refused(403, Send(far, HttpMethod.Get, "dashboard/financial?cityId=" + city));
            await Refused(403, Send(reader, HttpMethod.Get, "dashboard/financial"));
            await Refused(403, Send(captain, HttpMethod.Get, "dashboard/financial"));
            await Refused(400, Send(first, HttpMethod.Get, "dashboard/financial?from=2026-12-01T00:00:00Z"));
            await app.StopAsync();
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var db = Context(); await db.Database.EnsureDeletedAsync(); }
    }
}
