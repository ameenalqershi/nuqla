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
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Geography;

/// <summary>The real host composition: zones change only after a second person of the city
/// agrees, and the fleet is counted from stored duty, locations and waiting trips.</summary>
public sealed class ZoneApprovalHttpTests
{
    [PostgresFact]
    public async Task ASecondPersonAppliesTheZoneAndTheFleetIsCountedInside()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_zones_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero) };
        var city = global::RouteRegistrationTests.TestCity;
        UserAccount Control(string name, params string[] permissions)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null);
            account.SetPermissions(permissions);
            return account;
        }
        string[] all = ["map-01.listZones", "map-01.createZone", "map-01.updateZone", "map-01.requestZoneApproval", "map-01.listZoneRequests", "map-01.getFleetSnapshot"];
        var owner = Control("owner", all); var second = Control("second", all); var stranger = Control("stranger", all); var reader = Control("reader", "map-01.listZones");
        UserAccount Captain() => new(Guid.NewGuid(), IdentityTestHost.Phone(), "captain", clock.Now);
        var free = Captain(); var away = Captain(); var driving = Captain(); var asleep = Captain(); var rider = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), "rider", clock.Now);
        var first = new ServiceZone(Guid.NewGuid(), city, "Centre", [new(15.0, 44.0), new(15.0, 44.1), new(15.1, 44.1), new(15.1, 44.0)], true, 10000);
        var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var settings = global::RouteRegistrationTests.QualificationSettings();
        global::RouteRegistrationTests.EnableDocuments(settings);
        global::RouteRegistrationTests.EnableJoining(settings);
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, second, stranger, reader, free, away, driving, asleep, rider, category);
                db.Add(new FareTariff(Guid.NewGuid(), first.Id, category.Id, 1, 100, 200, 60, 500, 30, 10000, 1250, clock.Now.AddDays(-2), true));
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", all, clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 1)).Id;
                foreach (var (member, home) in new[] { (second, city), (stranger, Guid.NewGuid()), (reader, city) })
                    db.Add(new StaffAssignment(member.Id, role, home, member.FullName + "@example.test", owner.Id, clock.Now));
                var policy = Guid.Parse(settings["CashCycle:DocumentPolicyId"]!);
                foreach (var captain in new[] { free, away, driving, asleep })
                {
                    db.Add(new CaptainRegistrationRecord(captain.Id, city, clock.Now));
                    var review = new CaptainReviewRevision(captain.Id);
                    review.Approve(1, policy, 1, owner.Id, Guid.NewGuid());
                    db.Add(review);
                    var state = captain == asleep ? DutyState.Offline : captain == driving ? DutyState.Busy : DutyState.Online;
                    db.Add(new FleetDutyRecord(CaptainDuty.Restore(captain.Id, new(state, 2, captain == asleep ? null : clock.Now, null, null, null,
                        captain == driving ? Guid.NewGuid() : null, captain == asleep ? null : Guid.NewGuid()))));
                }
                await db.SaveChangesAsync();
                await using var tx = await db.Database.BeginTransactionAsync();
                new ZoneRepository(db).Add(first);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                foreach (var (captain, latitude) in new[] { (free, 15.05), (away, 16.0) })
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO geography.captain_locations("CaptainId","Latitude","Longitude","RecordedAt","AccuracyMeters","Sequence")
                        VALUES({captain.Id},{latitude},44.05,{clock.Now},5,1)
                        """);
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
            async Task<HttpResponseMessage> Send(HttpMethod method, string path, UserAccount who, object? body = null, long? version = null, string? key = null)
            {
                using var request = new HttpRequestMessage(method, "/api/v1/" + path);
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
            const string requests = "zones/approval-requests";
            ZoneInput Area(string name, double south, bool enabled = true) =>
                new(name, [new(south, 44.0), new(south, 44.1), new(south + 0.1, 44.1), new(south + 0.1, 44.0)], enabled, city, 10000);
            ZoneChangeRequest Fresh(ZoneInput input) => new(input);
            async Task<ZoneProposal[]> Waiting(UserAccount who) => (await Ok<ZoneProposalPage>(Send(HttpMethod.Get, requests, who))).Items.ToArray();

            // A proposal is checked before it waits for anyone.
            await Refused(403, Send(HttpMethod.Post, requests, reader, Fresh(Area("North", 15.2))));
            await Refused(403, Send(HttpMethod.Post, requests, stranger, Fresh(Area("North", 15.2))));
            await Refused(400, Send(HttpMethod.Post, requests, second, Fresh(Area("North", 15.2) with { PriceMultiplierBasisPoints = 12000 })));
            await Refused(400, Send(HttpMethod.Post, requests, second, Fresh(Area("North", 15.2) with { Polygon = [new(15, 44), new(15.1, 44)] })));
            await Refused(409, Send(HttpMethod.Post, requests, second, Fresh(Area("North", 15.1))));
            var north = Area("North", 15.2);
            await Refused(403, Send(HttpMethod.Post, "zones", owner, north));
            var key = Guid.NewGuid().ToString("N");
            var asked = await Ok<Approval>(Send(HttpMethod.Post, requests, second, Fresh(north), key: key));
            Assert.Equal(asked.Id, (await Ok<Approval>(Send(HttpMethod.Post, requests, second, Fresh(north), key: key))).Id);
            await Refused(409, Send(HttpMethod.Post, requests, owner, Fresh(north)));
            var waiting = Assert.Single(await Waiting(owner));
            Assert.Equal(("North", "second", (Guid?)null), (waiting.Input.Name, waiting.RequesterName, waiting.ZoneId));
            Assert.Empty(await Waiting(stranger));
            await Refused(403, Send(HttpMethod.Get, requests, reader));

            // Only a different person of the city applies exactly that, once, with the city's prices.
            await Refused(403, Send(HttpMethod.Post, "zones", second, north));
            await Refused(403, Send(HttpMethod.Post, "zones", stranger, north));
            await Refused(403, Send(HttpMethod.Post, "zones", owner, north with { Name = "Other" }));
            var created = await Ok<Zone>(Send(HttpMethod.Post, "zones", owner, waiting.Input));
            await Refused(403, Send(HttpMethod.Post, "zones", owner, waiting.Input));
            Assert.Empty(await Waiting(owner));
            await using (var db = Context())
            {
                var copy = await db.Set<FareTariff>().AsNoTracking().SingleAsync(t => t.ZoneId == created.Id);
                Assert.Equal((100L, 200L, 500L, 1250, category.Id, true), (copy.BaseFare, copy.PerKilometer, copy.MinimumFare, copy.CommissionBasisPoints, copy.CategoryId, copy.Enabled));
            }
            Assert.Equal(2, (await Ok<ZonePage>(Send(HttpMethod.Get, "zones", reader))).Items.Count);
            Assert.Empty((await Ok<ZonePage>(Send(HttpMethod.Get, "zones", stranger))).Items);

            // One available captain inside a zone; the one outside every zone is not available.
            async Task Waits(Guid zone)
            {
                var trip = Guid.NewGuid();
                await using var db = Context();
                await using var tx = await db.Database.BeginTransactionAsync();
                var tariff = new FareTariff(Guid.NewGuid(), zone, category.Id, 1, 100, 200, 60, 0, 30, 10000, 1250, clock.Now, true);
                var quote = FareCalculator.Issue(rider.Id, Guid.NewGuid(), Guid.NewGuid(), zone, category.Id, 4, 1500, 90, false, tariff, clock.Now, TimeSpan.FromMinutes(5));
                quote.BindRouteEvidence(new(zone, 1, 10000, zone, 1, 10000, 1, 15.24, 44.02, 15.25, 44.03, clock.Now));
                var presentation = new FareQuotePresentation(quote, new(new(quote.PickupId, "Pickup", "Pickup", 15.24, 44.02),
                    new(quote.DestinationId, "Destination", "Destination", 15.25, 44.03), "Economy", 45, 60));
                quote.MarkConsumed(trip, clock.Now.AddSeconds(1));
                db.AddRange(tariff, quote, presentation, TripLifecycle.CreateSearching(trip, rider.Id, InitialCashPolicy.MethodId, quote));
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            await Waits(created.Id);
            foreach (var who in new[] { owner, second })
            {
                var fleet = await Ok<FleetSnapshot>(Send(HttpMethod.Get, "fleet/snapshot", who));
                Assert.Equal((1, 1, 2), (fleet.Available, fleet.Busy, fleet.Offline));
                Assert.Equal([("Centre", "low", 1, 0), ("North", "high", 0, 1)],
                    fleet.Zones.OrderBy(z => z.ZoneName, StringComparer.Ordinal).Select(z => (z.ZoneName, z.Demand, z.AvailableCaptains, z.PendingTrips)));
            }
            await Refused(403, Send(HttpMethod.Get, "fleet/snapshot", reader));
            Assert.Equal((0, 0, 0), await Ok<FleetSnapshot>(Send(HttpMethod.Get, "fleet/snapshot", stranger)) is var none ? (none.Available, none.Busy, none.Offline) : default);
            var map = await Ok<ZoneDemandMap>(Send(HttpMethod.Get, "demand-map", free));
            var target = map.Zones.Single(z => z.Demand == "high").Center!;
            Assert.Equal((15.25, 44.05), (Math.Round(target.Latitude, 6), Math.Round(target.Longitude, 6)));
            await Refused(403, Send(HttpMethod.Get, "demand-map?cityId=" + Guid.NewGuid(), free));
            await Refused(403, Send(HttpMethod.Get, "demand-map", rider));

            // A new name may wait on nothing; closing the zone waits until its trips have started.
            ZoneChangeRequest Change(ZoneInput input, long version) => new(input, created.Id, version);
            await Refused(400, Send(HttpMethod.Post, requests, owner, Change(north, 1)));
            await Refused(412, Send(HttpMethod.Post, requests, owner, Change(north with { Name = "Upper" }, 2)));
            await Refused(409, Send(HttpMethod.Post, requests, owner, Change(north with { Enabled = false }, 1)));
            await Ok<Approval>(Send(HttpMethod.Post, requests, owner, Change(north with { Name = "Upper" }, 1)));
            await Refused(403, Send(HttpMethod.Put, "zones/" + created.Id, owner, north with { Name = "Upper" }, 1));
            var saved = await Ok<Zone>(Send(HttpMethod.Put, "zones/" + created.Id, second, north with { Name = "Upper" }, 1));
            Assert.Equal(("Upper", 2L), (saved.Name, saved.Version));

            // A proposal that nobody answered is worth nothing later.
            await Ok<Approval>(Send(HttpMethod.Post, requests, second, Change(north with { Name = "Late" }, 2)));
            await using (var db = Context()) await db.Database.ExecuteSqlRawAsync("""UPDATE "authorization".change_proposals SET "CreatedAt"="CreatedAt"-interval '4 days',"ExpiresAt"="ExpiresAt"-interval '4 days'""");
            Assert.Empty(await Waiting(owner));
            await Refused(403, Send(HttpMethod.Put, "zones/" + created.Id, owner, north with { Name = "Late" }, 2));
            await using (var db = Context())
                Assert.Equal(["zone.create", "zone.propose", "zone.propose", "zone.propose", "zone.update"],
                    (await db.Set<AuditEntry>().Where(a => a.ResourceType == "zone").Select(a => a.Action).ToListAsync()).Order(StringComparer.Ordinal));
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
