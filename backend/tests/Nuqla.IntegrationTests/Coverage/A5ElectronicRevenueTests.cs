using System.Net;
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
using Nuqla.Api.Payments;
using Nuqla.Api.Profiles;
using Nuqla.Api.Trips;
using Nuqla.Application.Finance;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Finance;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;
using Nuqla.Infrastructure.Wallets;
using FareQuote = Nuqla.Domain.Pricing.FareQuote;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Round five, topic A: a fare paid electronically is revenue at once. The captain's earning and the
/// company's commission are recorded in the transaction that captures the fare, once, and the financial dashboard,
/// the revenue report and the captain's earnings show it without any staff step, equal to the wallet journal. The
/// staff record-earning call stays and replays the same receipt. Every test runs the real host with the trial provider
/// on its own PostgreSQL database. Fixture people are invented.</summary>
public sealed class A5ElectronicRevenueTests
{
    private static Money Yer(long rials) => new(rials * 100, "YER");

    [PostgresFact]
    public Task WalletFareIsRevenueCommissionAndCaptainEarningAtOnceWithoutStaffAndEqualsTheWalletJournal() => A5World.Run(async w =>
    {
        await w.Fund(5000);
        Assert.Equal((0L, 0L), await w.Board());
        var fare = await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, Yer(1000)));
        Assert.Equal("succeeded", fare.Status);
        // No staff call: the fare is revenue, a tenth of it commission, and the captain's earning.
        Assert.Equal((1000L, 100L), await w.Board());
        var board = await w.Get<FinancialDashboard>(w.First, "dashboard/financial");
        Assert.Equal((0L, 100_000L, 0, 10_000), (board.Cash.MinorUnits, board.Electronic.MinorUnits, board.CashBasisPoints, board.ElectronicBasisPoints));
        Assert.Equal((1000L, 100L, 900L, 0L), await w.Report());
        Assert.Equal((1, 100_000L, 10_000L, 90_000L), await w.Earnings());
        await using (var db = w.Db())
        {
            var earning = await db.Set<CaptainEarning>().AsNoTracking().SingleAsync();
            Assert.Equal((fare.Id, w.Trips[0], w.Captain.Id, FinanceService.CapturePolicy), (earning.PaymentId, earning.TripId, earning.CaptainId, earning.PolicyId));
            Assert.Equal((100_000L, 10_000L, 90_000L), (earning.GrossMinor, earning.CommissionMinor, earning.NetMinor));
        }
        await w.SameAsJournal();

        // A coupon larger than the commission: the rider pays 700, the captain still keeps 900, the company bears the 300.
        var discounted = await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[3], PaymentSettlement.WalletProvider, Yer(700)));
        Assert.Equal("succeeded", discounted.Status);
        Assert.Equal((1700L, -100L), await w.Board());
        Assert.Equal((1700L, -100L, 1800L, 0L), await w.Report());
        Assert.Equal((2, 200_000L, 20_000L, 180_000L), await w.Earnings());
        Assert.Equal(1800, await w.Balance(w.Captain));
        await w.SameAsJournal();
        await w.Balanced();
    });

    [PostgresFact]
    public Task FourPaymentsAtOnceWithOneKeyAndARepeatedProviderConfirmationRecordOneEarningEach() => A5World.Run(async w =>
    {
        await w.Fund(5000);
        var key = A5World.NewKey();
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => w.Send(w.Rider, HttpMethod.Post, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, Yer(1000)), key: key)));
        var ids = new List<Guid>();
        foreach (var a in answers) ids.Add((await w.Decode<PaymentIntent>(a)).Id);
        var wallet = Assert.Single(ids.Distinct());
        // A provider fare: pending until the provider answers, and only then revenue.
        var pending = await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[1], await w.Provider(), Yer(1000)));
        Assert.Equal("pending", pending.Status);
        Assert.Equal((1000L, 100L), await w.Board());
        w.Clock.Now = w.Clock.Now.AddSeconds(4);
        // The answer arrives through the worker and the rider's reads at once, and again afterwards.
        await Task.WhenAll([w.Work(), w.Work(), w.Work(), .. Enumerable.Range(0, 3).Select(_ => w.Get<PaymentIntent>(w.Rider, $"payments/{pending.Id}"))]);
        await w.Work();
        Assert.Equal("succeeded", (await w.Get<PaymentIntent>(w.Rider, $"payments/{pending.Id}")).Status);
        await using (var db = w.Db())
        {
            Assert.Equal(1, await db.Set<CaptainEarning>().CountAsync(e => e.PaymentId == wallet));
            Assert.Equal(1, await db.Set<CaptainEarning>().CountAsync(e => e.PaymentId == pending.Id));
            Assert.Equal(2, await db.Set<CaptainEarning>().CountAsync());
            Assert.Equal(1, await db.Set<PaymentEventReceipt>().CountAsync(r => r.OperationId == pending.Id));
            // The database itself refuses a second earning for the same payment or trip.
            var first = await db.Set<CaptainEarning>().AsNoTracking().SingleAsync(e => e.PaymentId == wallet);
            db.Add(new CaptainEarning(first.PaymentId, w.Trips[2], w.Captain.Id, Guid.NewGuid(), Guid.NewGuid(), w.Rider.Id, 100_000, 10_000, w.Clock.Now));
            Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>((await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync())).InnerException).SqlState);
        }
        Assert.Equal((2000L, 200L), await w.Board());
        Assert.Equal((2, 200_000L, 20_000L, 180_000L), await w.Earnings());
        Assert.Equal(1800, await w.Balance(w.Captain));
        await w.SameAsJournal();
        await w.Balanced();
    });

    [PostgresFact]
    public Task StaffRecordEarningAfterwardsReplaysTheSameReceiptAndARefundLeavesTheRevenueAsItWas() => A5World.Run(async w =>
    {
        await w.Fund(5000);
        var fare = await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, Yer(1000)));
        CaptainEarning recorded;
        await using (var db = w.Db()) recorded = await db.Set<CaptainEarning>().AsNoTracking().SingleAsync(e => e.PaymentId == fare.Id);
        var expected = new FinanceService.EarningReceipt(recorded.Id, fare.Id, 100_000, 10_000, 90_000);
        // Twice at once, then once more: the receipt of the earning recorded at capture, and nothing added.
        var receipts = await Task.WhenAll(w.RecordEarning(fare.Id), w.RecordEarning(fare.Id));
        Assert.All(receipts, r => Assert.Equal(expected, r));
        Assert.Equal(expected, await w.RecordEarning(fare.Id));
        Assert.Equal((1000L, 100L), await w.Board());
        Assert.Equal((1, 100_000L, 10_000L, 90_000L), await w.Earnings());
        await using (var db = w.Db()) Assert.Equal(1, await db.Set<CaptainEarning>().CountAsync());

        // Refunds stay as they are: the company returns 300 to the rider's wallet, the captain's earning is not
        // reversed, and revenue and commission stay as collected; the refund is reported on its own.
        var refund = await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, Yer(300), "wrong_amount", "original"));
        Assert.Equal("succeeded", (await w.Post<Refund>(w.Second, $"refunds/{refund.Id}/decision", new Decision("approve"), 1)).Status);
        Assert.Equal((4300, 900), (await w.Balance(w.Rider), await w.Balance(w.Captain)));
        Assert.Equal((1000L, 100L), await w.Board());
        Assert.Equal((1000L, 100L, 900L, 300L), await w.Report());
        Assert.Equal((1, 100_000L, 10_000L, 90_000L), await w.Earnings());
        Assert.Equal(expected, await w.RecordEarning(fare.Id));
        await using (var db = w.Db())
        {
            var after = await db.Set<CaptainEarning>().AsNoTracking().SingleAsync();
            Assert.Equal((recorded.Id, recorded.GrossMinor, recorded.CommissionMinor, recorded.NetMinor, recorded.RecordedAt),
                (after.Id, after.GrossMinor, after.CommissionMinor, after.NetMinor, after.RecordedAt));
        }
        await w.SameAsJournal();
        await w.Balanced();
    });
}

/// <summary>A3World's host, with a fourth trip booked with a 300-rial coupon and one finished duty shift so the
/// captain's earnings cover the day. Each trip costs 1,000 rials, a tenth for the company.</summary>
internal sealed class A5World
{
    public required TestClock Clock { get; init; }
    public required DbContextOptions<NuqlaDbContext> Options { get; init; }
    public required HttpClient Client { get; init; }
    public required WebApplication App { get; init; }
    public required WireValidator Wire { get; init; }
    public required Dictionary<Guid, string> Tokens { get; init; }
    public required UserAccount First { get; init; }
    public required UserAccount Second { get; init; }
    public required UserAccount Rider { get; init; }
    public required UserAccount Captain { get; init; }
    public required List<Guid> Trips { get; init; }
    public NuqlaDbContext Db() => new(Options);
    public static string NewKey() => "a5-" + Guid.NewGuid().ToString("N");

    public async Task<HttpResponseMessage> Send(UserAccount who, HttpMethod method, string path, object? body = null, long? version = null, string? key = null)
    {
        using var request = new HttpRequestMessage(method, "/api/v1/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Tokens[who.Id]);
        if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", key ?? NewKey());
        if (version is { } v) request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        return await Client.SendAsync(request);
    }

    public async Task<T> Decode<T>(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
        return Wire.Decode<T>(text);
    }

    public async Task<T> Ok<T>(Task<HttpResponseMessage> pending) { using var response = await pending; return await Decode<T>(response); }
    public Task<T> Get<T>(UserAccount who, string path) => Ok<T>(Send(who, HttpMethod.Get, path));
    public Task<T> Post<T>(UserAccount who, string path, object body, long? version = null, string? key = null) => Ok<T>(Send(who, HttpMethod.Post, path, body, version, key));

    public async Task<long> Balance(UserAccount who) => (await Get<Wallet>(who, "wallet")).Available.MinorUnits / 100;
    public async Task<Guid> Provider() => (await Get<RiderPaymentProviderPage>(Rider, "payment-providers/available")).Items[0].Id;
    public async Task Work() { await using var scope = App.Services.CreateAsyncScope(); await scope.ServiceProvider.GetRequiredService<PaymentSettlement>().AdvanceAllAsync(default); }

    public async Task Fund(long rials)
    {
        var quote = await Post<TopUpQuote>(Rider, "wallet/top-up-quotes", new TopUpQuoteRequest(new(rials * 100, "YER"), await Provider()));
        var top = await Post<PaymentIntent>(Rider, "wallet/top-ups", new TopUpRequest(quote.Id));
        Clock.Now = Clock.Now.AddSeconds(4);
        Assert.Equal("succeeded", (await Get<PaymentIntent>(Rider, $"payments/{top.Id}")).Status);
        Assert.Equal(rials, await Balance(Rider));
    }

    /// <summary>Every read ends at the clock, exclusive: a second later, what was just recorded is inside it.</summary>
    private void Tick() => Clock.Now = Clock.Now.AddSeconds(1);

    /// <summary>Today's revenue and commission on the financial dashboard, in rials.</summary>
    public async Task<(long, long)> Board()
    {
        Tick();
        var d = await Get<FinancialDashboard>(First, "dashboard/financial");
        return (d.Revenue.MinorUnits / 100, d.Commission.MinorUnits / 100);
    }

    /// <summary>The revenue report of the last day: collected, commission, the captains' share and refunds, in rials.</summary>
    public async Task<(long, long, long, long)> Report()
    {
        Tick();
        var r = await Ok<RevenueReportSummary>(Send(First, HttpMethod.Post, "reports/revenue/summary", new ReportFilter(Clock.Now.AddDays(-1), Clock.Now)));
        return (r.GrossRevenue.MinorUnits / 100, r.Commission.MinorUnits / 100, r.CaptainPayable.MinorUnits / 100, r.Refunds.MinorUnits / 100);
    }

    /// <summary>The captain's own earnings: trips, gross, commission and net, in minor units.</summary>
    public async Task<(int, long, long, long)> Earnings()
    {
        Tick();
        var e = await Get<Earnings>(Captain, "earnings");
        return (e.Trips, e.Gross.MinorUnits, e.Commission.MinorUnits, e.Net.MinorUnits);
    }

    /// <summary>The staff record-earning call, by the first staff member, with a reconciled proof of the payment.</summary>
    public async Task<FinanceService.EarningReceipt> RecordEarning(Guid payment)
    {
        await using var db = Db();
        var login = await db.Set<LoginSession>().AsNoTracking().FirstAsync(s => s.ActorId == First.Id);
        var operation = await db.Set<PaymentOperation>().AsNoTracking().SingleAsync(p => p.Id == payment);
        var proof = new ApprovedEarning(payment, Guid.NewGuid(), Guid.NewGuid(), operation.ProviderId, operation.AmountMinor, true, "YER");
        db.ChangeTracker.Clear();
        return await new FinanceService(db, Clock, new Authority(proof)).RecordEarningAsync(new AuthenticatedActor(First.Id, login.Id, "control", []), payment, default);
    }

    private sealed class Authority(ApprovedEarning earning) : IFinanceAuthority
    {
        public Task<ApprovedEarning?> ReadEarningAsync(AuthenticatedActor actor, Guid paymentId, CancellationToken ct) => Task.FromResult<ApprovedEarning?>(earning);
        public Task<ApprovedWithdrawal?> ReadWithdrawalAsync(AuthenticatedActor actor, Guid reference, CancellationToken ct) => Task.FromResult<ApprovedWithdrawal?>(null);
        public Task<ApprovedPayoutTransition?> ReadTransitionAsync(AuthenticatedActor actor, Guid withdrawalId, long version, WithdrawalStatus next, CancellationToken ct) => Task.FromResult<ApprovedPayoutTransition?>(null);
    }

    /// <summary>The dashboard, the report and the captain's earnings equal the wallet journal of the captured fares:
    /// the riders paid the revenue, the captain was credited the revenue less the commission.</summary>
    public async Task SameAsJournal()
    {
        await using var db = Db();
        var fares = await db.Set<PaymentOperation>().AsNoTracking().Where(p => p.Kind == PaymentKind.Fare && p.Status == PaymentStatus.Succeeded).Select(p => p.Id).ToListAsync();
        var paid = await db.Set<WalletPosting>().AsNoTracking().Where(p => p.Kind == WalletPostingKind.Payment && fares.Contains(p.ReferenceId)).SumAsync(p => p.AmountMinor);
        var credited = await db.Set<WalletPosting>().AsNoTracking().Where(p => p.Kind == WalletPostingKind.Earning && fares.Contains(p.ReferenceId)).SumAsync(p => p.AmountMinor);
        // A provider fare is paid outside the wallet; what it collected is the operation's amount.
        var outside = await db.Set<PaymentOperation>().AsNoTracking().Where(p => fares.Contains(p.Id) && p.ProviderId != PaymentSettlement.WalletProvider).SumAsync(p => p.AmountMinor);
        Tick();
        var board = await Get<FinancialDashboard>(First, "dashboard/financial");
        Assert.Equal((paid + outside, paid + outside - credited), (board.Revenue.MinorUnits, board.Commission.MinorUnits));
        Assert.Equal(paid + outside, board.Electronic.MinorUnits);
        var (gross, commission, payable, _) = await Report();
        Assert.Equal((paid + outside, paid + outside - credited, credited), (gross * 100, commission * 100, payable * 100));
        var (_, _, _, net) = await Earnings();
        Assert.Equal(credited, net);
        Assert.Equal(credited, await db.Set<CaptainEarning>().AsNoTracking().SumAsync(e => e.NetMinor));
    }

    public async Task Balanced()
    {
        await using var db = Db();
        Assert.True((await new WalletReconciliationService(db).ReconcileAsync(default)).Balanced);
    }

    public static async Task Run(Func<A5World, Task> test)
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_cov_a5_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero) };
        var city = global::RouteRegistrationTests.TestCity;
        string[] all = OperationAuthorization.AllControlPermissions();
        UserAccount Control(string name)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null); account.SetPermissions(all);
            return account;
        }
        UserAccount Person(string role, string name) { var a = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), role, clock.Now); a.UpdateProfile(name, null, null); return a; }
        var owner = Control("owner"); var first = Control("first"); var second = Control("second");
        var rider = Person("rider", "راكب تجريبي"); var captain = Person("captain", "كابتن تجريبي");
        var settings = global::RouteRegistrationTests.QualificationSettings();
        global::RouteRegistrationTests.EnableDocuments(settings); global::RouteRegistrationTests.EnableJoining(settings); global::RouteRegistrationTests.EnablePayments(settings);
        var zone = Guid.NewGuid(); var trips = new List<Guid>();
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, first, second, rider, captain);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", all, clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 2)).Id;
                foreach (var member in new[] { first, second })
                    db.Add(new StaffAssignment(member.Id, role, city, member.FullName + "@example.test", owner.Id, clock.Now));
                db.Add(new CaptainRegistrationRecord(captain.Id, city, clock.Now));
                await using (var work = await new EfUnitOfWork(db).BeginAsync("coverage-a5", default))
                {
                    new ZoneRepository(db).Add(new(zone, city, "حدة", [new(15.2, 44.1), new(15.2, 44.4), new(15.5, 44.4), new(15.5, 44.1)], true, 10_000, 1));
                    await work.CommitAsync(default);
                }
                var start = clock.Now.AddHours(-1);
                var tariff = new FareTariff(Guid.NewGuid(), zone, Guid.NewGuid(), 1, 100_000, 0, 0, 0, 0, 10_000, 1000, start, true);
                db.Add(tariff);
                for (var i = 0; i < 4; i++)
                {
                    var at = start.AddMinutes(i * 10); var id = Guid.NewGuid();
                    var quote = FareCalculator.Issue(rider.Id, Guid.NewGuid(), Guid.NewGuid(), zone, tariff.CategoryId, 4, 1500, 90, false, tariff, at, TimeSpan.FromMinutes(5));
                    quote.BindRouteEvidence(new(zone, 1, 10_000, zone, 1, 10_000, 1, 15.35, 44.2, 15.4, 44.3, at));
                    db.Add(new FareQuotePresentation(quote, new(new(quote.PickupId, "Pickup", "Pickup", 15.35, 44.2), new(quote.DestinationId, "Destination", "Destination", 15.4, 44.3), "اقتصادي", 35, 60)));
                    quote.MarkConsumed(id, at.AddSeconds(1));
                    var trip = TripLifecycle.CreateSearching(id, rider.Id, PaymentSettlement.WalletProvider, quote, i == 3 ? 30_000 : 0);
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
            var world = new A5World
            {
                Clock = clock, Options = options.Options, Client = client, App = app, Wire = WireValidator.FromEmbeddedContract(), Tokens = tokens,
                First = first, Second = second, Rider = rider, Captain = captain, Trips = trips,
            };
            // No saved tip: the journal holds the fares alone.
            await world.Ok<Preferences>(world.Send(rider, HttpMethod.Put, "me/preferences", new Preferences("ar", true, false, 0)));
            await test(world);
            await app.StopAsync();
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var db = Context(); await db.Database.EnsureDeletedAsync(); }
    }
}
