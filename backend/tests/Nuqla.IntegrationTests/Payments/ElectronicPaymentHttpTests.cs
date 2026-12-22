using System.Text.Json;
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
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;
using Nuqla.Infrastructure.Wallets;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FareQuote = Nuqla.Domain.Pricing.FareQuote;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.IntegrationTests.Payments;

/// <summary>The real host with the trial provider: every amount goes through the same ledger, limits and
/// approvals a contracted provider would use.</summary>
public sealed class ElectronicPaymentHttpTests
{
    private const string NoKey = "(none)";
    private static Money Yer(long rials) => new(rials * 100, "YER");

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void TheTrialProviderNeverStartsOnALiveServer(string environment)
    {
        var settings = global::RouteRegistrationTests.QualificationSettings();
        settings["CashCycle:ProductionApproved"] = "true"; settings["Sms:Provider"] = "Twilio"; settings["Identity:OtpHashKey"] = new string('k', 40);
        settings["Identity:KeyDirectory"] = AppContext.BaseDirectory; settings["AllowedHosts"] = "api.example.test";
        global::RouteRegistrationTests.EnablePayments(settings);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Configuration.AddInMemoryCollection(settings);
        Assert.Contains("sandbox", Assert.Throws<InvalidOperationException>(() => CashCycleComposition.Configure(builder)).Message);
        builder.Configuration["Payments:Enabled"] = "false";
        Assert.DoesNotContain("sandbox", Record.Exception(() => CashCycleComposition.Configure(builder))?.Message ?? "");
    }

    [PostgresFact]
    public async Task MoneyMovesFromTopUpToTripToCaptainAndBack()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_payments_" + Guid.NewGuid().ToString("N") + "_test";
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
        var owner = Control("owner", all); var first = Control("first", all); var second = Control("second", all); var far = Control("far", all); var reader = Control("reader", "trp-01.getTrip");
        var rider = Person("rider", "أحمد محمد"); var friend = Person("rider", "سالم علي حسن"); var captain = Person("captain", "كابتن أول");
        var settings = global::RouteRegistrationTests.QualificationSettings();
        global::RouteRegistrationTests.EnableDocuments(settings); global::RouteRegistrationTests.EnableJoining(settings); global::RouteRegistrationTests.EnablePayments(settings);
        settings["Risk:PairTripsPerDay"] = "3"; settings["Promotions:Enabled"] = "true"; settings["Promotions:MaximumUsesPerRider"] = "1"; settings["Promotions:InviteUrl"] = "https://api.example.test/invite/";
        var zone = Guid.NewGuid(); var trips = new List<TripLifecycle>(); FareTariff tariff = null!;
        (FareQuote, TripLifecycle, FareQuotePresentation) Assigned(DateTimeOffset at, Guid? who = null)
        {
            var id = Guid.NewGuid();
            var quote = FareCalculator.Issue(who ?? rider.Id, Guid.NewGuid(), Guid.NewGuid(), zone, tariff.CategoryId, 4, 1500, 90, false, tariff, at, TimeSpan.FromMinutes(5));
            quote.BindRouteEvidence(new(zone, 1, 10_000, zone, 1, 10_000, 1, 15.35, 44.2, 15.4, 44.3, at));
            var shown = new FareQuotePresentation(quote, new(new(quote.PickupId, "Pickup", "Pickup", 15.35, 44.2), new(quote.DestinationId, "Destination", "Destination", 15.4, 44.3), "اقتصادي", 35, 60));
            quote.MarkConsumed(id, at.AddSeconds(1));
            var trip = TripLifecycle.CreateSearching(id, who ?? rider.Id, InitialCashPolicy.MethodId, quote);
            trip.Assign(1, captain.Id, Guid.NewGuid(), at.AddSeconds(2));
            return (quote, trip, shown);
        }
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, first, second, far, reader, rider, friend, captain);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", all, clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 2)).Id;
                foreach (var (member, home) in new[] { (first, city), (second, city), (reader, city), (far, Guid.NewGuid()) })
                    db.Add(new StaffAssignment(member.Id, role, home, member.FullName + "@example.test", owner.Id, clock.Now));
                db.Add(new CaptainRegistrationRecord(captain.Id, city, clock.Now));
                await using (var work = await new EfUnitOfWork(db).BeginAsync("payments-test", default))
                {
                    new ZoneRepository(db).Add(new(zone, city, "حدة", [new(15.2, 44.1), new(15.2, 44.4), new(15.5, 44.4), new(15.5, 44.1)], true, 10_000, 1));
                    await work.CommitAsync(default);
                }
                var start = clock.Now.AddHours(-1);
                tariff = new FareTariff(Guid.NewGuid(), zone, Guid.NewGuid(), 1, 100_000, 0, 0, 0, 0, 10_000, 1000, start, true);
                db.Add(tariff);
                for (var i = 0; i < 3; i++)
                {
                    var at = start.AddMinutes(i * 10); var (quote, trip, shown) = Assigned(at); var id = trip.Id;
                    db.Add(shown); trip.MarkArrived(2, captain.Id, at.AddSeconds(3)); trip.MarkStarted(3, captain.Id, at.AddSeconds(4));
                    trip.MarkCompleted(4, captain.Id, new(id, 4, Guid.NewGuid(), Guid.NewGuid(), 2500, 60, false, at.AddSeconds(94)), tariff, at.AddSeconds(94));
                    db.AddRange(quote, trip); trips.Add(trip);
                }
                await db.SaveChangesAsync();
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
            builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>();
            builder.Services.AddScoped<WalletReadService>(); builder.Services.AddScoped<CashMethodCatalog>(); builder.Services.AddScoped<CashConfirmationService>();
            var composition = CashCycleComposition.Configure(builder);
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
            composition.Map(app); Nuqla.Api.Wallets.WalletEndpoints.MapWalletReads(app); app.MapCashPaymentMethods();
            app.MapProfiles(); app.MapTripRead(); app.MapCashConfirmation();
            await app.StartAsync();
            var tokens = new Dictionary<Guid, string>();
            async Task SignIn()
            {
                await using var scope = app.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>(); var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
                foreach (var person in await db.Set<UserAccount>().ToListAsync()) tokens[person.Id] = sessions.Create(person).AccessToken;
                await db.SaveChangesAsync();
            }
            await SignIn();
            using var client = app.GetTestClient();
            var wire = WireValidator.FromEmbeddedContract();
            async Task<HttpResponseMessage> Send(UserAccount who, HttpMethod method, string path, object? body = null, long? version = null, string? key = null)
            {
                using var request = new HttpRequestMessage(method, "/api/v1/" + path);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens[who.Id]);
                if (method != HttpMethod.Get && key != NoKey) request.Headers.TryAddWithoutValidation("Idempotency-Key", key ?? Guid.NewGuid().ToString("N"));
                if (version is { } v) request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
                if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
                return await client.SendAsync(request);
            }
            async Task Problem(HttpStatusCode status, string code, Task<HttpResponseMessage> pending)
            {
                using var response = await pending; var text = await response.Content.ReadAsStringAsync();
                Assert.True(status == response.StatusCode, $"{(int)response.StatusCode} {text}");
                Assert.Equal(code, JsonDocument.Parse(text).RootElement.GetProperty("code").GetString());
            }
            async Task<T> Ok<T>(Task<HttpResponseMessage> pending)
            {
                using var response = await pending; var text = await response.Content.ReadAsStringAsync();
                Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
                return wire.Decode<T>(text);
            }
            async Task Refused(HttpStatusCode status, Task<HttpResponseMessage> pending)
            { using var response = await pending; Assert.True(status == response.StatusCode, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}"); }
            Task<T> Get<T>(UserAccount who, string path) => Ok<T>(Send(who, HttpMethod.Get, path));
            Task<T> Post<T>(UserAccount who, string path, object body, long? version = null, string? key = null) => Ok<T>(Send(who, HttpMethod.Post, path, body, version, key));
            async Task<long> Balance(UserAccount who) => (await Get<Wallet>(who, "wallet")).Available.MinorUnits / 100;
            async Task<PaymentIntent> TopUp(long rials, Guid provider) =>
                await Post<PaymentIntent>(rider, "wallet/top-ups", new TopUpRequest((await Post<TopUpQuote>(rider, "wallet/top-up-quotes", new TopUpQuoteRequest(Yer(rials), provider))).Id));

            // Everything the trial provider touches says so.
            var providers = (await Get<RiderPaymentProviderPage>(rider, "payment-providers/available")).Items;
            Assert.Equal(7, providers.Count); Assert.All(providers, p => Assert.Contains("تجريبي", p.Name));
            Assert.Equal("sandbox", (await Get<Wallet>(rider, "wallet")).Mode);
            Assert.Equal(["cash", "wallet", "provider"], (await Get<PaymentMethodPage>(rider, "payment-methods")).Items.Select(m => m.Kind).Distinct());
            var jawali = providers[0].Id;

            // Top-up: nothing is credited before the provider answers, and once afterwards.
            await Refused(HttpStatusCode.BadRequest, Send(rider, HttpMethod.Post, "wallet/top-up-quotes", new TopUpQuoteRequest(Yer(99), jawali)));
            await Refused(HttpStatusCode.BadRequest, Send(rider, HttpMethod.Post, "wallet/top-up-quotes", new TopUpQuoteRequest(Yer(5000), Guid.NewGuid())));
            var quote1 = await Post<TopUpQuote>(rider, "wallet/top-up-quotes", new TopUpQuoteRequest(Yer(5000), jawali));
            await Refused(HttpStatusCode.NotFound, Send(friend, HttpMethod.Post, "wallet/top-ups", new TopUpRequest(quote1.Id)));
            var key = Guid.NewGuid().ToString("N");
            var top = await Post<PaymentIntent>(rider, "wallet/top-ups", new TopUpRequest(quote1.Id), key: key);
            Assert.Equal(("pending", "topUp"), (top.Status, top.Kind)); Assert.Equal(0, await Balance(rider));
            Assert.Equal(top.Id, (await Post<PaymentIntent>(rider, "wallet/top-ups", new TopUpRequest(quote1.Id), key: key)).Id);
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Post, "wallet/top-ups", new TopUpRequest(quote1.Id)));
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Get, $"payments/{top.Id}/receipt"));
            clock.Now = clock.Now.AddSeconds(4);
            await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Get<PaymentIntent>(rider, $"payments/{top.Id}")));
            Assert.Equal("succeeded", (await Get<PaymentIntent>(rider, $"payments/{top.Id}")).Status); Assert.Equal(5000, await Balance(rider));
            Assert.Equal(providers[0].Name, (await Get<PaymentReceipt>(rider, $"payments/{top.Id}/receipt")).ProviderName);
            await Refused(HttpStatusCode.NotFound, Send(friend, HttpMethod.Get, $"payments/{top.Id}"));

            // A refused and an unanswered payment credit nothing. The worker finishes what nobody watches.
            var refused = await TopUp(1013, jawali); var silent = await TopUp(1014, jawali);
            clock.Now = clock.Now.AddSeconds(4);
            async Task Work() { await using var scope = app.Services.CreateAsyncScope(); await scope.ServiceProvider.GetRequiredService<PaymentSettlement>().AdvanceAllAsync(default); }
            await Work();
            refused = await Get<PaymentIntent>(rider, $"payments/{refused.Id}"); Assert.Equal(("failed", "insufficient_funds"), (refused.Status, refused.FailureCode));
            Assert.Equal("pending", (await Get<PaymentIntent>(rider, $"payments/{silent.Id}")).Status);
            clock.Now = clock.Now.AddMinutes(11); await Work();
            Assert.Equal("expired", (await Get<PaymentIntent>(rider, $"payments/{silent.Id}")).FailureCode); Assert.Equal(5000, await Balance(rider));
            var stale = await Post<TopUpQuote>(rider, "wallet/top-up-quotes", new TopUpQuoteRequest(Yer(700), jawali));
            clock.Now = clock.Now.AddMinutes(11); await SignIn();
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Post, "wallet/top-ups", new TopUpRequest(stale.Id)));

            // Transfer to another rider: the name is only hinted at.
            await Refused(HttpStatusCode.NotFound, Send(rider, HttpMethod.Post, "wallet/transfer-quotes", new TransferQuoteRequest(captain.Phone, Yer(500))));
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Post, "wallet/transfer-quotes", new TransferQuoteRequest(friend.Phone, Yer(5001))));
            var send = await Post<TransferQuote>(rider, "wallet/transfer-quotes", new TransferQuoteRequest(friend.Phone, Yer(500), "شكرًا"));
            Assert.Equal("سالم ح.", send.RecipientDisplayName); Assert.DoesNotContain(friend.Phone[4..10], send.MaskedRecipient);
            Assert.Equal("completed", (await Post<TransferReceipt>(rider, "wallet/transfers", new TransferRequest(send.Id))).Status);
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Post, "wallet/transfers", new TransferRequest(send.Id)));
            Assert.Equal((4500, 500), (await Balance(rider), await Balance(friend)));

            // Fare from the wallet with the saved 10% tip. Commission 10% of 1,000.
            await Ok<Preferences>(Send(rider, HttpMethod.Put, "me/preferences", new Preferences("ar", true, false, 1000)));
            Assert.Equal(1000, (await Get<Preferences>(rider, "me/preferences")).AutoTipBasisPoints);
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Post, "payments", new PaymentRequest(trips[0].Id, PaymentSettlement.WalletProvider, Yer(999))));
            await Refused(HttpStatusCode.NotFound, Send(friend, HttpMethod.Post, "payments", new PaymentRequest(trips[0].Id, PaymentSettlement.WalletProvider, Yer(1000))));
            var race = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Send(rider, HttpMethod.Post, "payments", new PaymentRequest(trips[0].Id, PaymentSettlement.WalletProvider, Yer(1000)))));
            Assert.Single(race, r => r.IsSuccessStatusCode); Assert.All(race.Where(r => !r.IsSuccessStatusCode), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
            Assert.Equal((3400, 1000), (await Balance(rider), await Balance(captain)));
            foreach (var who in new[] { rider, captain })
            {
                var paid = await Get<Trip>(who, $"trips/{trips[0].Id}");
                Assert.Equal(("succeeded", "wallet"), (paid.PaymentStatus, paid.PaymentMethod.Kind));
            }
            var invoice = await Get<TripReceipt>(rider, $"trips/{trips[0].Id}/receipt");
            Assert.Equal((Yer(1000), Yer(100), Yer(1100)), (invoice.Fare, invoice.Tip, invoice.Paid));
            await Refused(HttpStatusCode.Conflict, Send(captain, HttpMethod.Post, $"trips/{trips[0].Id}/cash-confirmation", version: 5));
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Post, "tips", new TipRequest(trips[0].Id, Yer(50))));

            // Fare straight through the provider; the captain is credited only when it succeeds.
            await Ok<Preferences>(Send(rider, HttpMethod.Put, "me/preferences", new Preferences("ar", true, false, 0)));
            var direct = await Post<PaymentIntent>(rider, "payments", new PaymentRequest(trips[1].Id, jawali, Yer(1000)));
            Assert.Equal("pending", direct.Status); Assert.Equal("pending", (await Get<Trip>(rider, $"trips/{trips[1].Id}")).PaymentStatus);
            // The captain is told why, so he neither takes cash nor keeps trying.
            await Problem(HttpStatusCode.Conflict, "payment_pending", Send(captain, HttpMethod.Post, $"trips/{trips[1].Id}/cash-confirmation", version: 5));
            clock.Now = clock.Now.AddSeconds(4);
            Assert.Equal("succeeded", (await Get<PaymentIntent>(rider, $"payments/{direct.Id}")).Status);
            Assert.Equal((3400, 1900), (await Balance(rider), await Balance(captain)));
            await Post<PaymentIntent>(rider, "tips", new TipRequest(trips[1].Id, Yer(50)));
            Assert.Equal((3350, 1950), (await Balance(rider), await Balance(captain)));
            async Task<string[]> Told(UserAccount who)
            {
                await using var db = Context();
                return await db.Set<RecipientNotice>().Where(n => n.RecipientId == who.Id && n.Kind == "payment").Select(n => n.Title).ToArrayAsync();
            }
            Assert.Equal(2, (await Told(captain)).Count(t => t == "دفع الراكب إلكترونيًا"));
            Assert.Equal((1, 2), ((await Told(rider)).Count(t => t == "شُحنت محفظتك"), (await Told(rider)).Count(t => t == "لم يكتمل الشحن")));

            // An operation no provider knows is reported, and the refused fare after it is still finished and told to both.
            var unknown = PaymentOperation.Reserve(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), trips[2].Id, rider.Id, PaymentKind.Tip, null, 5000, clock.Now.AddMinutes(-1));
            var refusedFare = PaymentOperation.Reserve(Guid.NewGuid(), Guid.NewGuid(), jawali, trips[2].Id, rider.Id, PaymentKind.Fare, null, 101_300, clock.Now.AddSeconds(-30));
            await using (var db = Context()) { db.AddRange(unknown, refusedFare); await db.SaveChangesAsync(); }
            await Assert.ThrowsAsync<ArgumentException>(Work);
            await using (var db = Context())
            {
                Assert.Equal(PaymentStatus.Failed, (await db.Set<PaymentOperation>().SingleAsync(p => p.Id == refusedFare.Id)).Status);
                await db.Set<PaymentOperation>().Where(p => p.Id == unknown.Id).ExecuteDeleteAsync();
            }
            Assert.Contains("لم يكتمل دفع الرحلة", await Told(rider)); Assert.Contains("لم يكتمل الدفع الإلكتروني", await Told(captain));

            // Cash first closes the electronic way.
            await Ok<TripCashConfirmation>(Send(captain, HttpMethod.Post, $"trips/{trips[2].Id}/cash-confirmation", version: 5));
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Post, "payments", new PaymentRequest(trips[2].Id, PaymentSettlement.WalletProvider, Yer(1000))));

            // Refund: requested by one, decided by another, never above what was paid, inside their city.
            var fare = (await Get<PaymentIntentPage>(first, "payments?limit=50")).Items.Single(p => p.Kind == "fare" && p.TripId == trips[0].Id);
            RefundRequest Ask(Guid payment, long rials, string method = "original") => new(payment, Yer(rials), "wrong_amount", method);
            await Refused(HttpStatusCode.Forbidden, Send(reader, HttpMethod.Post, "refunds", Ask(fare.Id, 400)));
            await Refused(HttpStatusCode.NotFound, Send(far, HttpMethod.Post, "refunds", Ask(fare.Id, 400)));
            var refund = await Post<Refund>(first, "refunds", Ask(fare.Id, 400));
            Assert.Equal(("pending", "wallet"), (refund.Status, refund.RefundMethod));
            await Refused(HttpStatusCode.Conflict, Send(second, HttpMethod.Post, "refunds", Ask(fare.Id, 601)));
            await Refused(HttpStatusCode.Conflict, Send(first, HttpMethod.Post, $"refunds/{refund.Id}/decision", new Decision("approve"), 1));
            await Refused(HttpStatusCode.NotFound, Send(far, HttpMethod.Post, $"refunds/{refund.Id}/decision", new Decision("approve"), 1));
            Assert.Equal("succeeded", (await Post<Refund>(second, $"refunds/{refund.Id}/decision", new Decision("approve"), 1)).Status);
            Assert.Equal(3750, await Balance(rider)); Assert.Equal(1950, await Balance(captain));
            Assert.Equal(Yer(400), (await Get<PaymentIntent>(rider, $"payments/{fare.Id}")).Refunded);
            var outside = await Post<Refund>(first, "refunds", Ask(direct.Id, 1000));
            Assert.Equal("original", outside.RefundMethod);
            Assert.Equal("approved", (await Post<Refund>(second, $"refunds/{outside.Id}/decision", new Decision("approve"), 1)).Status);
            clock.Now = clock.Now.AddSeconds(4); await Work();
            Assert.Equal("succeeded", (await Get<RefundPage>(first, "refunds")).Items.Single(r => r.Id == outside.Id).Status);
            Assert.Equal(3750, await Balance(rider)); Assert.Equal("refunded", (await Get<Trip>(rider, $"trips/{trips[1].Id}")).PaymentStatus);
            var declined = await Post<Refund>(first, "refunds", Ask(fare.Id, 100));
            await Refused(HttpStatusCode.BadRequest, Send(second, HttpMethod.Post, $"refunds/{declined.Id}/decision", new Decision("reject"), 1));
            Assert.Equal("rejected", (await Post<Refund>(second, $"refunds/{declined.Id}/decision", new Decision("reject", "not_justified"), 1)).Status);

            // Withdrawal: held at once, returned on rejection or failure, gone only when the provider paid.
            await Refused(HttpStatusCode.BadRequest, Send(captain, HttpMethod.Post, "payout-methods", new PayoutMethodInput(jawali, "+967123456789")));
            Assert.Equal(7, (await Get<RiderPaymentProviderPage>(captain, "payment-providers/available")).Items.Count);
            var account = await Post<PayoutMethod>(captain, "payout-methods", new PayoutMethodInput(jawali, "+967771234567"));
            Assert.Equal("•••• 567", account.MaskedAccount);
            Assert.Equal(account.Id, (await Post<PayoutMethod>(captain, "payout-methods", new PayoutMethodInput(jawali, "+967771234567"))).Id);
            await Refused(HttpStatusCode.Conflict, Send(captain, HttpMethod.Post, "withdrawals", new WithdrawalRequest(Yer(1951), account.Id)));
            async Task<Withdrawal> Ask2(long rials) => await Post<Withdrawal>(captain, "withdrawals", new WithdrawalRequest(Yer(rials), account.Id));
            var w1 = await Ask2(1000);
            Assert.Equal("pending", w1.Status); Assert.Equal(950, await Balance(captain));
            await Refused(HttpStatusCode.Conflict, Send(captain, HttpMethod.Post, "withdrawals", new WithdrawalRequest(Yer(100), account.Id)));
            Assert.Empty((await Get<WithdrawalPage>(far, "withdrawals")).Items);
            Assert.Equal("كابتن أول", Assert.Single((await Get<WithdrawalPage>(first, "withdrawals")).Items).CaptainName);
            Assert.Equal("rejected", (await Post<Withdrawal>(first, $"withdrawals/{w1.Id}/decision", new Decision("reject", "wrong_account"), 1)).Status);
            Assert.Equal(1950, await Balance(captain));
            var w2 = await Ask2(813);
            Assert.Equal("processing", (await Post<Withdrawal>(first, $"withdrawals/{w2.Id}/decision", new Decision("approve"), 1)).Status);
            clock.Now = clock.Now.AddSeconds(4);
            Assert.Equal(("failed", "account_rejected"), (await Get<Withdrawal>(captain, $"withdrawals/{w2.Id}")) is var f ? (f.Status, f.ReasonCode) : default);
            Assert.Equal(1950, await Balance(captain));
            var w3 = await Ask2(1500);
            await Post<Withdrawal>(first, $"withdrawals/{w3.Id}/decision", new Decision("approve"), 1);
            await Refused(HttpStatusCode.Conflict, Send(first, HttpMethod.Post, $"withdrawals/{w3.Id}/decision", new Decision("reject", "wrong_account"), 2));
            clock.Now = clock.Now.AddSeconds(4); await Work();
            Assert.Equal("succeeded", (await Get<Withdrawal>(captain, $"withdrawals/{w3.Id}")).Status);
            var left = await Get<Wallet>(captain, "wallet"); Assert.Equal((Yer(450), Yer(0)), (left.Available, left.Held));
            Assert.DoesNotContain((await Get<LedgerEntryPage>(captain, "wallet/entries")).Items, e => e.Kind == "payout");

            // A wrong wallet number is corrected by its owner, once for each version, and not under an open request.
            Assert.Equal(1, account.Version);
            await Refused(HttpStatusCode.Forbidden, Send(rider, HttpMethod.Put, $"payout-methods/{account.Id}", new PayoutMethodInput(jawali, "+967771234568"), 1));
            await Refused(HttpStatusCode.NotFound, Send(captain, HttpMethod.Put, $"payout-methods/{Guid.NewGuid()}", new PayoutMethodInput(jawali, "+967771234568"), 1));
            await Refused(HttpStatusCode.PreconditionFailed, Send(captain, HttpMethod.Put, $"payout-methods/{account.Id}", new PayoutMethodInput(jawali, "+967771234568"), 7));
            await Refused(HttpStatusCode.BadRequest, Send(captain, HttpMethod.Put, $"payout-methods/{account.Id}", new PayoutMethodInput(jawali, "+967123456789"), 1));
            var corrected = await Ok<PayoutMethod>(Send(captain, HttpMethod.Put, $"payout-methods/{account.Id}", new PayoutMethodInput(jawali, "+967771234568"), 1));
            Assert.Equal((account.Id, 2L, true), (corrected.Id, corrected.Version, corrected.MaskedAccount.EndsWith("568")));
            // The captain reads the account back masked; nobody else reads it.
            Assert.Equal(corrected, Assert.Single((await Get<PayoutMethodPage>(captain, "payout-methods")).Items));
            await Refused(HttpStatusCode.Forbidden, Send(rider, HttpMethod.Get, "payout-methods"));
            await Refused(HttpStatusCode.Forbidden, Send(first, HttpMethod.Get, "payout-methods"));
            var w4 = await Post<Withdrawal>(captain, "withdrawals", new WithdrawalRequest(Yer(100), account.Id));
            await Refused(HttpStatusCode.Conflict, Send(captain, HttpMethod.Put, $"payout-methods/{account.Id}", new PayoutMethodInput(jawali, "+967771234569"), 2));
            await Post<Withdrawal>(first, $"withdrawals/{w4.Id}/decision", new Decision("reject", "needs_review"), 1);

            // Staff of the city see the balance of a customer, never the movements, and the look is recorded.
            var balance = await Balance(rider);
            Assert.Equal((rider.Id, Yer(balance)), await Get<Wallet>(first, $"riders/{rider.Id}/wallet") is var seen ? (seen.Id, seen.Available) : default);
            await Refused(HttpStatusCode.NotFound, Send(far, HttpMethod.Get, $"riders/{rider.Id}/wallet"));
            await Refused(HttpStatusCode.Forbidden, Send(reader, HttpMethod.Get, $"riders/{rider.Id}/wallet"));

            // What happened to a trip, in pages, for staff only.
            var events = await Get<TripStatusEventPage>(first, $"trips/{trips[0].Id}/events?limit=2");
            Assert.Equal(2, events.Items.Count);
            Assert.NotEqual(events.Items[0], (await Get<TripStatusEventPage>(first, $"trips/{trips[0].Id}/events?cursor={events.NextCursor}")).Items[0]);
            await Refused(HttpStatusCode.Forbidden, Send(rider, HttpMethod.Get, $"trips/{trips[0].Id}/events"));
            await Refused(HttpStatusCode.Forbidden, Send(far, HttpMethod.Get, $"trips/{trips[0].Id}/events"));

            // The two people of a trip reach each other only while it runs.
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Post, $"trips/{trips[0].Id}/contact", new ContactTarget("captain")));
            Guid running;
            await using (var db = Context())
            {
                var (quote, trip, shown) = Assigned(clock.Now.AddMinutes(-2)); running = trip.Id;
                db.AddRange(quote, trip, shown); await db.SaveChangesAsync();
            }
            Assert.Equal("tel:" + captain.Phone, (await Post<ContactSession>(rider, $"trips/{running}/contact", new ContactTarget("captain"))).ContactUri);
            Assert.Equal("tel:" + rider.Phone, (await Post<ContactSession>(captain, $"trips/{running}/contact", new ContactTarget("rider"))).ContactUri);
            await Refused(HttpStatusCode.Forbidden, Send(rider, HttpMethod.Post, $"trips/{running}/contact", new ContactTarget("rider")));
            await Refused(HttpStatusCode.NotFound, Send(friend, HttpMethod.Post, $"trips/{running}/contact", new ContactTarget("captain")));
            await Refused(HttpStatusCode.Forbidden, Send(reader, HttpMethod.Post, $"trips/{running}/contact", new ContactTarget("rider")));
            await Refused(HttpStatusCode.NotFound, Send(far, HttpMethod.Post, $"trips/{running}/contact", new ContactTarget("rider")));
            // Each request carries a valid key, and a repeat answers the first one without opening the number again.
            foreach (var bad in new[] { NoKey, "", "   ", "short-key", "a key with spaces in it", new string('k', 129) })
                await Problem(HttpStatusCode.BadRequest, "validation_failed", Send(first, HttpMethod.Post, $"trips/{running}/contact", new ContactTarget("rider"), key: bad));
            var call = Guid.NewGuid().ToString("N");
            var opened = await Post<ContactSession>(first, $"trips/{running}/contact", new ContactTarget("rider"), key: call);
            Assert.Equal("tel:" + rider.Phone, opened.ContactUri);
            Assert.Equal(clock.Now.AddMinutes(5), opened.ExpiresAt, TimeSpan.FromMilliseconds(1));
            var again = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Post<ContactSession>(first, $"trips/{running}/contact", new ContactTarget("rider"), key: call)));
            Assert.All(again, a => Assert.Equal(opened, a));
            await Problem(HttpStatusCode.Conflict, "idempotency_conflict", Send(first, HttpMethod.Post, $"trips/{running}/contact", new ContactTarget("captain"), key: call));
            // A key is the sender's own: the same key from someone else opens nothing of the first one's.
            await Refused(HttpStatusCode.NotFound, Send(far, HttpMethod.Post, $"trips/{running}/contact", new ContactTarget("rider"), key: call));
            var riderCall = Guid.NewGuid().ToString("N");
            Assert.Equal("tel:" + captain.Phone, (await Post<ContactSession>(rider, $"trips/{running}/contact", new ContactTarget("captain"), key: riderCall)).ContactUri);
            await using (var db = Context())
            {
                Assert.Equal(1, await db.Set<AuditEntry>().CountAsync(a => a.ActorId == first.Id && a.Action == "trip.contact"));
                var kept = await db.IdempotencyRecords.Where(r => r.OperationId == "createTripContact").Select(r => r.ResponseJson).ToListAsync();
                Assert.Equal(4, kept.Count);
                Assert.All(kept, json => { Assert.DoesNotContain(rider.Phone, json); Assert.DoesNotContain(captain.Phone, json); });
            }
            // Once the contact expires, its key no longer opens it; a new request does.
            clock.Now = clock.Now.AddMinutes(6); await SignIn();
            await Problem(HttpStatusCode.Conflict, "state_conflict", Send(rider, HttpMethod.Post, $"trips/{running}/contact", new ContactTarget("captain"), key: riderCall));
            Assert.True((await Post<ContactSession>(rider, $"trips/{running}/contact", new ContactTarget("captain"))).ExpiresAt > clock.Now);
            await using (var db = Context())
            {
                Assert.Equal(["rider.wallet", "trip.contact"], await db.Set<AuditEntry>().Where(a => a.ActorId == first.Id && (a.Action == "rider.wallet" || a.Action == "trip.contact")).Select(a => a.Action).OrderBy(a => a).ToArrayAsync());
                Assert.DoesNotContain(await db.Set<AuditEntry>().Select(a => a.After).ToListAsync(), x => x?.Contains(rider.Phone) == true);
                await db.Set<TripLifecycle>().Where(t => t.Id == running).ExecuteDeleteAsync();
            }

            // Providers, the day and matching.
            var state = await Get<PaymentProviderStatus>(first, $"payment-providers/{jawali}");
            Assert.Equal(("sandbox", true, 1L), (state.Mode, state.Enabled, state.Version));
            async Task<string> Health() => (await Get<SystemStatus>(first, "system/status")).Services.Single(x => x.ServiceName == "payments").Status;
            Assert.Equal("healthy", await Health());
            await Refused(HttpStatusCode.Conflict, Send(first, HttpMethod.Put, $"payment-providers/{jawali}", new PaymentProviderUpdate(true, "production"), 1));
            Assert.Equal("unavailable", (await Ok<PaymentProviderStatus>(Send(first, HttpMethod.Put, $"payment-providers/{jawali}", new PaymentProviderUpdate(false, "sandbox"), 1))).Status);
            Assert.Equal("degraded", await Health());
            var companies = (await Get<PaymentProviderStatusPage>(first, "payment-providers")).Items;
            Assert.Equal(7, companies.Count); Assert.Equal((jawali, "unavailable"), companies.Where(p => !p.Enabled).Select(p => (p.Id, p.Status)).Single());
            await Refused(HttpStatusCode.Forbidden, Send(reader, HttpMethod.Get, "payment-providers"));
            await Refused(HttpStatusCode.Forbidden, Send(reader, HttpMethod.Get, $"payment-providers/{jawali}"));
            await Refused(HttpStatusCode.Forbidden, Send(rider, HttpMethod.Get, $"payment-providers/{jawali}"));
            await Refused(HttpStatusCode.Forbidden, Send(rider, HttpMethod.Get, "payment-providers"));
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Post, "wallet/top-up-quotes", new TopUpQuoteRequest(Yer(5000), jawali)));
            var summary = await Get<PaymentOperationsSummary>(first, "payments/summary");
            Assert.Equal(Yer(6000), summary.Providers[0].Amount); Assert.Equal(("نقداً", Yer(1000)), (summary.Providers[^1].ProviderName, summary.Providers[^1].Amount));
            // Two top-ups and the refused fare.
            Assert.Equal((3, 0), (summary.FailedCount, summary.RefundCount));
            var records = new List<Reconciliation>(); string? cursor = null;
            do { var page = await Get<ReconciliationPage>(first, "reconciliations?limit=2" + (cursor is null ? "" : "&cursor=" + cursor)); records.AddRange(page.Items); cursor = page.NextCursor; } while (cursor is not null);
            Assert.Equal(4, records.Count); Assert.Equal(4, records.Select(r => r.Id).Distinct().Count()); Assert.All(records, r => Assert.Equal("matched", r.Status));
            var record = $"reconciliations/{records[0].Id}";
            Assert.Equal(records[0], await Get<Reconciliation>(first, record));
            await Refused(HttpStatusCode.NotFound, Send(first, HttpMethod.Get, $"reconciliations/{Guid.NewGuid()}"));
            await Refused(HttpStatusCode.Forbidden, Send(reader, HttpMethod.Get, record));
            // Another city's finance staff neither see these records nor approve them.
            Assert.Empty((await Get<ReconciliationPage>(far, "reconciliations")).Items);
            foreach (var r in records)
            {
                await Refused(HttpStatusCode.NotFound, Send(far, HttpMethod.Get, $"reconciliations/{r.Id}"));
                await Refused(HttpStatusCode.NotFound, Send(far, HttpMethod.Post, $"reconciliations/{r.Id}/decision", new Decision("approve"), 1));
            }
            await Refused(HttpStatusCode.Forbidden, Send(reader, HttpMethod.Post, record + "/decision", new Decision("approve"), 1));
            Assert.Equal("approved", (await Post<Reconciliation>(first, $"reconciliations/{records[0].Id}/decision", new Decision("approve"), 1)).Status);
            await Refused(HttpStatusCode.Conflict, Send(first, HttpMethod.Post, $"reconciliations/{records[0].Id}/decision", new Decision("approve"), 2));
            // One authorized person is enough, and the audit log names them once.
            await using (var db = Context()) Assert.Equal(first.Id, (await db.Set<AuditEntry>().SingleAsync(a => a.Action == "reconciliation.approve" && a.ResourceId == records[0].Id)).ActorId);

            // An invitation is named once, before the first trip. The inviter earns a personal offer after it, while an amount is set.
            var invited = Person("rider", "مدعو"); var late = Person("rider", "مدعو آخر");
            clock.Now = clock.Now.AddMinutes(1);
            await using (var db = Context()) { invited = new(invited.Id, invited.Phone, "rider", clock.Now); late = new(late.Id, late.Phone, "rider", clock.Now); db.AddRange(invited, late); await db.SaveChangesAsync(); }
            await SignIn();
            var invite = (await Get<Referral>(friend, "referral")).Code;
            async Task<int> Reward() { await using var scope = app.Services.CreateAsyncScope(); return await scope.ServiceProvider.GetRequiredService<Nuqla.Infrastructure.Promotions.InvitationService>().RewardAsync(default); }
            async Task Finish(UserAccount who)
            {
                await using var db = Context(); var at = clock.Now.AddMinutes(-3);
                var (quote, trip, shown) = Assigned(at, who.Id);
                trip.MarkArrived(2, captain.Id, at.AddSeconds(3)); trip.MarkStarted(3, captain.Id, at.AddSeconds(4));
                trip.MarkCompleted(4, captain.Id, new(trip.Id, 4, Guid.NewGuid(), Guid.NewGuid(), 2500, 60, false, at.AddSeconds(94)), tariff, at.AddSeconds(94));
                db.AddRange(quote, trip, shown); await db.SaveChangesAsync();
            }
            await Refused(HttpStatusCode.NotFound, Send(invited, HttpMethod.Post, "referral/redemptions", new ReferralRedemption("NOBODY")));
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Post, "referral/redemptions", new ReferralRedemption(invite)));
            // Someone who has travelled is told the same about a code that is nobody's.
            await Refused(HttpStatusCode.NotFound, Send(rider, HttpMethod.Post, "referral/redemptions", new ReferralRedemption("NOBODY")));
            await Refused(HttpStatusCode.Conflict, Send(friend, HttpMethod.Post, "referral/redemptions", new ReferralRedemption(invite)));
            await Refused(HttpStatusCode.Forbidden, Send(captain, HttpMethod.Post, "referral/redemptions", new ReferralRedemption(invite)));
            foreach (var who in new[] { invited, invited, late }) Assert.NotEqual(invite, (await Post<Referral>(who, "referral/redemptions", new ReferralRedemption(invite))).Code);
            clock.Now = clock.Now.AddMinutes(5);
            await Finish(late); Assert.Equal(0, await Reward());
            await using (var db = Context()) { db.Add(new Nuqla.Domain.Administration.SettingRevision("invitation.reward", 2, "50000", first.Id, clock.Now)); await db.SaveChangesAsync(); }
            Assert.Equal(0, await Reward());
            clock.Now = clock.Now.AddMinutes(5);
            await Finish(invited); Assert.Equal(1, await Reward()); Assert.Equal(0, await Reward());
            var gift = Assert.Single((await Get<PromotionPage>(friend, "promotions")).Items);
            Assert.Equal((Yer(500), "fixed"), (gift.DiscountAmount, gift.DiscountKind));
            Assert.Empty((await Get<PromotionPage>(rider, "promotions")).Items); Assert.Empty((await Get<PromotionPage>(first, "promotions")).Items);
            Assert.True((await Post<CouponResult>(friend, "coupons/check", new CouponCheck(gift.Code))).Eligible);
            Assert.Equal("coupon_not_found", (await Post<CouponResult>(rider, "coupons/check", new CouponCheck(gift.Code))).ReasonCode);
            await using (var db = Context()) await db.Set<TripLifecycle>().Where(t => t.RiderId == invited.Id || t.RiderId == late.Id).ExecuteDeleteAsync();

            // Three trips of one rider with one captain in a day are worth a look.
            await using (var scope = app.Services.CreateAsyncScope()) await scope.ServiceProvider.GetRequiredService<Nuqla.Infrastructure.Administration.RiskDetector>().ScanAsync(default);
            var pair = (await Get<FraudReviewPage>(first, "fraud-reviews?limit=50")).Items.Single(r => r.AlertType == "repeated_pair");
            Assert.Equal((captain.Id, "captain", Yer(3000)), (pair.AccountId, pair.AccountRole, pair.Amount)); Assert.Contains(pair.PaymentId, trips.Select(t => t.Id));

            // The journal balances, refuses to end a hold twice, and an account with money cannot be deleted.
            await using (var db = Context())
            {
                var report = await new WalletReconciliationService(db).ReconcileAsync(default);
                Assert.True(report.Balanced); Assert.Equal((3750 + 500 + 450) * 100, report.FundingMinor);
                db.Add(Nuqla.Domain.Wallets.WalletPosting.Create(Nuqla.Domain.Wallets.WalletPostingKind.Payout, w1.Id, Guid.NewGuid(), captain.Id, null, 100_000, clock.Now));
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            }
            await Refused(HttpStatusCode.Conflict, Send(rider, HttpMethod.Post, "me/deletion/challenge", new { }));
            await using (var db = Context())
            {
                Assert.True(await db.Set<RecipientNotice>().CountAsync(n => n.Kind == "payment") >= 5);
                Assert.True(await db.Set<AuditEntry>().CountAsync(a => a.Action.StartsWith("refund.") || a.Action.StartsWith("withdrawal.") || a.Action.StartsWith("provider.") || a.Action.StartsWith("reconciliation.")) >= 10);
            }
        }
        finally { await using var db = Context(); await db.Database.GetService<IRelationalDatabaseCreator>().DeleteAsync(); }
    }
}
