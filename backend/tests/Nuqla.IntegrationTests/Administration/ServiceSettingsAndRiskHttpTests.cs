using Microsoft.AspNetCore.Builder;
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
using Nuqla.Application.Administration;
using Nuqla.Application.Finance;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Administration;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Infrastructure.Administration;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Nuqla.IntegrationTests.Administration;

public sealed class ServiceSettingsAndRiskHttpTests
{
    [Theory]
    [InlineData("support.phone", "+967771234567", "+967771234567")]
    [InlineData("support.phone", "", "")]
    [InlineData("support.phone", "771234567", null)]
    [InlineData("demand.levels", "5000:10000", "5000:10000")]
    [InlineData("demand.levels", "10000:5000", null)]
    [InlineData("demand.levels", "", null)]
    [InlineData("demand.trips_per_captain", "02", "2")]
    [InlineData("demand.trips_per_captain", "11", null)]
    [InlineData("captain.weekly_goal", "80:500000", "80:500000")]
    [InlineData("captain.weekly_goal", "80", null)]
    [InlineData("invitation.reward", "050000", "50000")]
    [InlineData("invitation.reward", "", "")]
    [InlineData("invitation.reward", "99", null)]
    [InlineData("collection.wallet", "{\"account\":\"1\",\"name\":\"n\",\"beneficiary\":\"b\"}", "{\"name\":\"n\",\"beneficiary\":\"b\",\"account\":\"1\"}")]
    [InlineData("collection.wallet", "{\"name\":\"n\",\"account\":\"1\"}", null)]
    [InlineData("collection.office", "{\"hours\":\"8-4\"}", null)]
    [InlineData("collection.office", "not json", null)]
    [InlineData("trip.arrival_meters", "0150", "150")]
    [InlineData("trip.arrival_meters", "49", null)]
    [InlineData("trip.no_show_seconds", "330", null)]
    [InlineData("invitation.join_days", "", null)]
    [InlineData("payment.limits", "10000:50000", "10000:50000")]
    [InlineData("payment.limits", "50000:10000", null)]
    [InlineData("captain.levels", "40:430:100:450:150:470", "40:430:100:450:150:470")]
    [InlineData("captain.levels", "40:430:30:450:150:470", null)]
    [InlineData("captain.levels", "40:430:100:420:150:470", null)]
    [InlineData("app.android_url", "https://play.google.com/store/apps/details?id=x", "https://play.google.com/store/apps/details?id=x")]
    [InlineData("app.android_url", "https://example.com/app", null)]
    [InlineData("app.apple_url", "", "")]
    [InlineData("service.cities", "[]", null)]
    [InlineData("service.cities", "[null]", null)]
    [InlineData("service.cities", "[{\"id\":\"3c9b7c0e-5a0d-4c53-9a51-8f2d8c0e7a11\",\"name\":\"صنعاء\",\"enabled\":false}]", null)]
    [InlineData("unknown", "1", null)]
    public void OnlyCompleteValuesAreAccepted(string key, string typed, string? stored) => Assert.Equal(stored, ServiceSettings.Normalize(key, typed));

    [Fact]
    public async Task AGoalChangedDuringAWeekCountsFromTheNextOne()
    {
        var week = new CashSettlementWeek(TimeZoneInfo.FindSystemTimeZoneById("Asia/Aden"), DayOfWeek.Saturday);
        var thursday = new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
        var settings = new Fixed("60:300000", thursday); var old = new CashWeeklyGoal(80, 500_000, week);
        Assert.Equal(80, (await settings.GoalAsync(old, week, week.StartOf(thursday), default))!.Trips);
        Assert.Equal(60, (await settings.GoalAsync(old, week, week.StartOf(thursday.AddDays(7)), default))!.Trips);
        Assert.Null(await new Fixed("", thursday).GoalAsync(old, week, week.StartOf(thursday.AddDays(7)), default));
    }
    private sealed class Fixed(string value, DateTimeOffset from) : IServiceSettings
    { public Task<string?> ReadAsync(string key, DateTimeOffset? at, CancellationToken ct) => Task.FromResult(at is null || at >= from ? value : null); }

    [PostgresFact]
    public async Task StaffChangeSettingsAndReviewUnusualOperations()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_administration_" + Guid.NewGuid().ToString("N") + "_test";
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
        var owner = Control("owner", all); var second = Control("second", all); var local = Control("local", all); var far = Control("far", all); var reader = Control("reader", "trp-01.getTrip");
        var rider = Person("rider", "راكب"); var friend = Person("rider", "صديق"); var captain = Person("captain", "كابتن"); var other = Person("captain", "كابتن ثان");
        var settings = global::RouteRegistrationTests.QualificationSettings();
        global::RouteRegistrationTests.EnableDocuments(settings); global::RouteRegistrationTests.EnableJoining(settings); global::RouteRegistrationTests.EnablePayments(settings);
        settings["CashFinance:Collection:Office:Address"] = "شارع حدة";
        foreach (var (name, value) in new[] { ("EnableReportedNoShow", "true"), ("NoShowPolicyId", Guid.NewGuid().ToString()), ("NoShowPolicyVersion", "1"), ("NoShowMinimumWaitSeconds", "300"), ("EnableReassignment", "true"),
            ("ReassignmentPolicyId", Guid.NewGuid().ToString()), ("ReassignmentPolicyVersion", "1"), ("MaximumReassignments", "2"), ("ReassignmentReasons:0", "rider_request"), ("MaximumOffersPerRevision", "5") }) settings["CashCycle:" + name] = value;
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, second, local, far, reader, rider, friend, captain, other);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", all, clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 2)).Id;
                foreach (var (member, home) in new (UserAccount, Guid?)[] { (second, null), (local, city), (reader, null), (far, Guid.NewGuid()) })
                    db.Add(new StaffAssignment(member.Id, role, home, member.FullName + "@example.test", owner.Id, clock.Now));
                db.AddRange(new CaptainRegistrationRecord(captain.Id, city, clock.Now), new CaptainRegistrationRecord(other.Id, city, clock.Now));
                await db.SaveChangesAsync();
            }
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            settings["ConnectionStrings:Nuqla"] = cs.ConnectionString;
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddNuqla();
            Nuqla.Api.Fleet.FleetEndpoints.AddFleetCatalog(builder.Services);
            Nuqla.Api.Support.SupportServiceRegistration.AddSupportRepository(builder.Services);
            builder.Services.RemoveAll<TimeProvider>(); builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>(); builder.Services.AddScoped<Nuqla.Infrastructure.Wallets.WalletReadService>();
            builder.Services.AddScoped<Nuqla.Infrastructure.Payments.CashMethodCatalog>(); builder.Services.AddScoped<Nuqla.Infrastructure.Trips.CashConfirmationService>();
            var composition = CashCycleComposition.Configure(builder);
            builder.Host.UseServiceProviderFactory(new DefaultServiceProviderFactory(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }));
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
            composition.Map(app);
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
            async Task<HttpResponseMessage> Send(UserAccount who, HttpMethod method, string path, object? body = null, long? version = null, string? key = null)
            {
                using var request = new HttpRequestMessage(method, "/api/v1/" + path);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens[who.Id]);
                if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString("N"));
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
            async Task Refused(HttpStatusCode status, Task<HttpResponseMessage> pending)
            { using var response = await pending; Assert.True(status == response.StatusCode, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}"); }
            Task<HttpResponseMessage> Put(UserAccount who, string key, string value, long version, bool? approve = null) => Send(who, HttpMethod.Put, "settings/" + key, new SettingInput(value, approve), version);
            async Task<Setting> Read(UserAccount who, string key) => (await Ok<SettingPage>(Send(who, HttpMethod.Get, "settings"))).Items.Single(s => s.Key == key);

            // Before any change the deployment's values are shown. Only staff of every city see them.
            Assert.Equal(("+9671000000", 1L), (await Read(owner, "support.phone")) is var first ? (first.Value, first.Version) : default);
            Assert.Contains("شارع حدة", (await Read(owner, "collection.office")).Value);
            foreach (var who in new[] { local, reader, rider }) await Refused(HttpStatusCode.Forbidden, Send(who, HttpMethod.Get, "settings"));
            await Refused(HttpStatusCode.Forbidden, Put(local, "support.phone", "+967770000001", 1));

            // The support number changes at once for riders and captains.
            await Refused(HttpStatusCode.BadRequest, Put(owner, "support.phone", "123", 1));
            await Refused(HttpStatusCode.NotFound, Put(owner, "secret.key", "1", 1));
            Assert.Equal(2, (await Ok<Setting>(Put(owner, "support.phone", "+967770000001", 1))).Version);
            await Refused(HttpStatusCode.PreconditionFailed, Put(second, "support.phone", "+967770000002", 1));
            Assert.Equal("+967770000001", (await Ok<SupportContact>(Send(captain, HttpMethod.Get, "support/contact"))).Phone);
            await Ok<Setting>(Put(owner, "support.phone", "", 2));
            await Refused(HttpStatusCode.NotFound, Send(rider, HttpMethod.Get, "support/contact"));

            // Money destinations: one proposes, another confirms exactly that.
            const string account = "{\"name\":\"محفظة\",\"beneficiary\":\"المالك\",\"account\":\"0000001\"}", changed = "{\"name\":\"محفظة\",\"beneficiary\":\"المالك\",\"account\":\"0000002\"}";
            var proposed = await Ok<Setting>(Put(owner, "collection.wallet", account, 1));
            Assert.Equal(("", 1L, account, true), (proposed.Value, proposed.Version, proposed.PendingValue, proposed.PendingMine));
            await Refused(HttpStatusCode.Conflict, Put(owner, "collection.wallet", account, 1, true));
            await Ok<Setting>(Put(owner, "collection.wallet", changed, 1));
            await Refused(HttpStatusCode.Conflict, Put(second, "collection.wallet", account, 1, true));
            Assert.False((await Read(second, "collection.wallet")).PendingMine);
            Assert.Equal((changed, 2L, null), (await Ok<Setting>(Put(second, "collection.wallet", changed, 1, true))) is var done ? (done.Value, done.Version, done.PendingValue) : default);
            await Ok<Setting>(Put(owner, "collection.wallet", account, 2));
            Assert.Null((await Ok<Setting>(Put(second, "collection.wallet", changed, 2))).PendingValue);
            await Refused(HttpStatusCode.BadRequest, Put(second, "collection.wallet", changed, 2));
            await Ok<Setting>(Put(owner, "collection.office", "", 1));
            await Ok<Setting>(Put(second, "collection.office", "", 1, true));
            await Ok<Setting>(Put(owner, "demand.levels", "6000:12000", 1)); await Ok<Setting>(Put(owner, "demand.trips_per_captain", "3", 1));
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var live = scope.ServiceProvider.GetRequiredService<IServiceSettings>();
                Assert.Equal("0000002", Assert.Single(await live.ChannelsAsync(scope.ServiceProvider.GetRequiredService<CashCollectionChannels>(), default)).Account);
                var demand = await live.ApplyAsync(scope.ServiceProvider.GetRequiredService<FleetDemandReadPolicy>(), default); Assert.Equal((6000, 12000), (demand.LowBelowBasisPoints, demand.HighAtOrAboveBasisPoints));
                Assert.Equal(3, (await live.ApplyAsync(scope.ServiceProvider.GetRequiredService<ForecastPolicy>(), default)).TripsPerCaptainPerSlot);
            }

            // Every other working value: shown as deployed, then used by the next request.
            var page1 = await Ok<SettingPage>(Send(owner, HttpMethod.Get, "settings?limit=100"));
            Assert.All(page1.Items, s => Assert.Equal(s.Value, ServiceSettings.Normalize(s.Key, s.Value)));
            Assert.All(new[] { "captain.levels", "trip.arrival_meters", "trip.no_show_seconds", "trip.start_code_seconds", "trip.quote_seconds", "trip.reassignments", "payment.limits", "risk.pair_trips", "service.cities", "invitation.reward" },
                key => Assert.Contains(page1.Items, s => s.Key == key));
            await using (var scope = app.Services.CreateAsyncScope()) Assert.Equal(1, scope.ServiceProvider.GetRequiredService<VerifiedTripArrivalPolicy>().Version);
            async Task Alone(string key, string value) => Assert.Null((await Ok<Setting>(Put(owner, key, value, 1))).PendingValue);
            async Task Together(string key, string value)
            {
                Assert.Equal(value, (await Ok<Setting>(Put(owner, key, value, 1))).PendingValue);
                Assert.Equal(value, (await Ok<Setting>(Put(second, key, value, 1, true))).Value);
            }
            await Alone("trip.arrival_meters", "150"); await Alone("trip.no_show_seconds", "600"); await Alone("trip.start_code_seconds", "300"); await Alone("trip.quote_seconds", "120");
            await Alone("trip.reassignments", "3"); await Alone("captain.levels", "40:430:100:450:150:470");
            await Together("payment.limits", "20000:900000"); await Together("risk.failed_top_ups", "4"); await Together("invitation.reward", "50000");
            await using (var scope = app.Services.CreateAsyncScope())
            {
                T Now<T>() where T : notnull => scope.ServiceProvider.GetRequiredService<T>();
                var arrival = Now<VerifiedTripArrivalPolicy>(); arrival.Validate(); Assert.Equal((150d, 1_000_002L), (arrival.RadiusMeters, arrival.Version));
                Assert.Equal(600, Now<ReportedNoShowPolicy>().MinimumWaitSeconds); Assert.Equal(TimeSpan.FromMinutes(5), Now<TripStartCodePolicy>().Lifetime);
                Assert.Equal(TimeSpan.FromMinutes(2), Now<Nuqla.Application.Pricing.FareRequestLimits>().Lifetime); Assert.Equal(3, Now<TripReassignmentPolicy>().MaximumReleases);
                Assert.Equal(("silver", (int?)100), Now<CaptainLevels>().Of(40, 4.3)); Assert.Equal(4, Now<RiskPolicy>().FailedTopUps);
                Assert.Equal((20_000L, 900_000L), (Now<Nuqla.Application.Payments.ElectronicPaymentPolicy>().MinimumMinor, Now<Nuqla.Application.Payments.ElectronicPaymentPolicy>().MaximumMinor));
            }
            await Ok<Setting>(Put(owner, "risk.failed_top_ups", "5", 2)); await Ok<Setting>(Put(second, "risk.failed_top_ups", "5", 2, true));

            // A second city opens for captains at once. A city in use is switched off, never removed.
            var aden = new City(Guid.NewGuid(), "عدن", true); var cities = OperatingValues.ReadCities((await Read(owner, "service.cities")).Value)!;
            await Alone("service.cities", OperatingValues.Of([.. cities, aden]));
            Assert.Contains((await Ok<CityPage>(Send(captain, HttpMethod.Get, "cities"))).Items, c => c.Name == "عدن");
            await Refused(HttpStatusCode.BadRequest, Put(owner, "service.cities", OperatingValues.Of(cities), 2));
            await Ok<Setting>(Put(owner, "service.cities", OperatingValues.Of([.. cities, aden with { Enabled = false }]), 2));
            Assert.DoesNotContain((await Ok<CityPage>(Send(captain, HttpMethod.Get, "cities"))).Items, c => c.Name == "عدن");

            // Unusual operations of the last day.
            var provider = Guid.NewGuid();
            TopUp Add(UserAccount who, long rials, int minutesAgo, string? failure)
            {
                var t = new TopUp(who.Id, provider, rials * 100, clock.Now.AddMinutes(-minutesAgo), TimeSpan.FromMinutes(10));
                t.Submit(clock.Now.AddMinutes(-minutesAgo)); t.Finish(failure, clock.Now.AddMinutes(-minutesAgo).AddSeconds(5)); return t;
            }
            PayoutAccount Wallet(UserAccount who) => new(who.Id, provider, "+967770000009", clock.Now.AddDays(-30));
            async Task<int> Scan() { await using var scope = app.Services.CreateAsyncScope(); return await scope.ServiceProvider.GetRequiredService<RiskDetector>().ScanAsync(default); }
            Assert.Equal(0, await Scan());
            var mine = Wallet(captain);
            PayoutRequest Paid(long rials, int daysAgo)
            {
                var p = new PayoutRequest(mine, rials * 100, clock.Now.AddDays(-daysAgo)); p.Decide(owner.Id, true, null, clock.Now.AddDays(-daysAgo)); p.Finish(null, clock.Now.AddDays(-daysAgo)); return p;
            }
            await using (var db = Context())
            {
                for (var i = 0; i < 4; i++) db.Add(Add(friend, 1000, 10 + i, "insufficient_funds"));
                await db.SaveChangesAsync();
            }
            Assert.Equal(0, await Scan()); // Four refusals are ordinary; the fifth is not.
            await using (var db = Context())
            {
                db.AddRange(Add(friend, 1000, 5, "insufficient_funds"), Add(rider, 8000, 20, null), Add(rider, 8000, 18, null), Add(rider, 700, 300, null), Add(rider, 700, 200, null));
                var moved = new WalletTransfer(rider.Id, friend.Id, 1_500_000, null, clock.Now.AddMinutes(-5), TimeSpan.FromMinutes(10)); moved.Complete(clock.Now.AddMinutes(-4));
                db.AddRange(moved, mine, Wallet(other), Paid(1000, 20), Paid(1000, 13), Paid(1000, 6));
                await db.SaveChangesAsync();
                db.Add(new PayoutRequest(mine, 900_000, clock.Now.AddMinutes(-3))); await db.SaveChangesAsync();
            }
            Assert.Equal(5, await Scan()); Assert.Equal(0, await Scan());
            var rows = new List<FraudReview>(); string? cursor = null;
            do { var page = await Ok<FraudReviewPage>(Send(local, HttpMethod.Get, "fraud-reviews?limit=2" + (cursor is null ? "" : "&cursor=" + cursor))); rows.AddRange(page.Items); cursor = page.NextCursor; } while (cursor is not null);
            Assert.Equal(["duplicate_payment", "failed_top_ups", "quick_transfer", "shared_payout_account", "unusual_withdrawal"], rows.Select(r => r.AlertType).Order());
            Assert.All(rows, r => Assert.Equal("pending", r.Status));
            var large = rows.Single(r => r.AlertType == "unusual_withdrawal"); Assert.Equal((captain.Id, "captain", new Money(900_000, "YER")), (large.AccountId, large.AccountRole, large.Amount));

            // The decision stays inside the city, happens once, and blocks nobody.
            await Refused(HttpStatusCode.Forbidden, Send(reader, HttpMethod.Get, "fraud-reviews"));
            await Refused(HttpStatusCode.NotFound, Send(far, HttpMethod.Get, "fraud-reviews/" + large.Id));
            await Refused(HttpStatusCode.Forbidden, Send(reader, HttpMethod.Get, "fraud-reviews/" + large.Id));
            var opened = await Ok<FraudReview>(Send(local, HttpMethod.Get, "fraud-reviews/" + large.Id));
            Assert.Equal((large.Id, large.AlertType, large.AccountId, large.Amount, "pending", 1L), (opened.Id, opened.AlertType, opened.AccountId, opened.Amount, opened.Status, opened.Version));
            await Refused(HttpStatusCode.NotFound, Send(far, HttpMethod.Post, $"fraud-reviews/{large.Id}/decision", new Decision("approve"), 1));
            await Refused(HttpStatusCode.BadRequest, Send(local, HttpMethod.Post, $"fraud-reviews/{large.Id}/decision", new Decision("reject"), 1));
            var again = Guid.NewGuid().ToString("N");
            for (var i = 0; i < 2; i++) Assert.Equal(("rejected", "confirmed_fraud", 2L), (await Ok<FraudReview>(Send(local, HttpMethod.Post, $"fraud-reviews/{large.Id}/decision", new Decision("reject", "confirmed_fraud"), 1, again))) is var d ? (d.Status, d.ReasonCode, d.Version) : default);
            await Refused(HttpStatusCode.Conflict, Send(second, HttpMethod.Post, $"fraud-reviews/{large.Id}/decision", new Decision("approve"), 2));
            Assert.Equal("approved", (await Ok<FraudReview>(Send(second, HttpMethod.Post, $"fraud-reviews/{rows.Single(r => r.AlertType == "duplicate_payment").Id}/decision", new Decision("approve"), 1))).Status);
            Assert.Equal(0, await Scan());
            await using (var db = Context())
            {
                Assert.Equal("active", (await db.Set<UserAccount>().SingleAsync(a => a.Id == captain.Id)).Status);
                Assert.Equal(2, await db.Set<AuditEntry>().CountAsync(a => a.Action == "risk.decide"));
                Assert.Equal(27, await db.Set<AuditEntry>().CountAsync(a => a.Action.StartsWith("setting.")));
                Assert.Equal(18, await db.Set<SettingRevision>().CountAsync());
            }
        }
        finally { await using var db = Context(); await db.Database.GetService<IRelationalDatabaseCreator>().DeleteAsync(); }
    }
}
