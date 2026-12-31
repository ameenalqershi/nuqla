using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nuqla.Api.Composition;
using Nuqla.Api.Pricing;
using Nuqla.Api.Fleet;
using Nuqla.Api.Dispatch;
using Nuqla.Application.Dispatch;
using Nuqla.Infrastructure.Dispatch;
using Nuqla.Api.Trips;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Application.Trips;
using Nuqla.Domain.Dispatch;
using Nuqla.Infrastructure.CaptainOnboarding;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;
using StoredQuote = Nuqla.Domain.Pricing.FareQuote;
using WireQuote = Nuqla.Contracts.V1.FareQuote;

namespace Nuqla.IntegrationTests.Pricing;

// Qualification-only: actual serial production EF mappings, migrations, stores and
// application services. Google and not-yet-implemented CAP-01 review authority
// are controlled external inputs, not claims of live provider qualification.
public sealed class CoordinatedFareStorageTests
{
    [PostgresFact]
    public async Task PersistedFleetAndGeographyDriveIdempotentVerifiedQuote()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        Assert.EndsWith("_test", new NpgsqlConnectionStringBuilder(connection).Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        var isolated = new NpgsqlConnectionStringBuilder(connection)
        {
            Database = "nuqla_prc_storage_" + Guid.NewGuid().ToString("N") + "_test"
        };
        NuqlaDbContext.Configure(options, isolated.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);

        var created = false;
        try
        {
            var now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
            var clock = new TestClock { Now = now };
            var rider = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
            var captain = Guid.NewGuid();
            var category = new FleetCategory(Guid.NewGuid(), "Qualification category", 4, true, null);
            // Synthetic coordinates isolated from other test fixtures.
            var zone = new ServiceZone(Guid.NewGuid(), Guid.NewGuid(), "Qualification zone",
                [new(-48, -126), new(-48, -125), new(-47, -125), new(-47, -126)], true, 10000);
            var vehicle = new RegisteredVehicle(Guid.NewGuid(), captain, category, "Make", "Model", "Test", "White", 4, 2020);
            vehicle.Review(1, true, category, true);
            var duty = new CaptainDuty(captain);
            duty.GoOnline(1, true, vehicle.Eligibility(category, true), now);
            var point = new GeoCoordinate(-47.31, -125.21);
            var io = new ControlledProvider(now, point);
            var request = new FareRequest(io.Pickup, io.Destination, category.Id);
            var tariff = new FareTariff(Guid.NewGuid(), zone.Id, category.Id, 1,
                100, 200, 60, 0, 30, 15000, 1250, now, true);
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                created = true;
                await DatabaseMigrator.MigrateAsync(db);
                var work = new EfUnitOfWork(db);
                await using (var tx = await work.BeginAsync(FleetTransaction.LockKey, default))
                {
                    db.AddRange(category, vehicle, new FleetDutyRecord(duty), tariff);
                    db.Add(new UserAccount(captain, IdentityTestHost.Phone(), "captain", now));
                    db.Add(new UserAccount(rider.Id, IdentityTestHost.Phone(), "rider", now));
                    new ZoneRepository(db).Add(zone);
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT pg_advisory_xact_lock(hashtextextended({TrackingTransaction.LockKey(captain)}, 0))");
                    await new TrackingRepository(db).StoreLatestAsync(captain, new(point, now, 5, 1), default);
                    await tx.CommitAsync(default);
                }
            }

            async Task<WireQuote> Issue(string key, bool approved)
            {
                await using var db = Context();
                var work = new EfUnitOfWork(db);
                var catalog = new EfFleetCatalogStore(db);
                var fleet = new FleetDispatchService(catalog, new EfFleetDutyStore(db),
                    new CatalogEligibilitySource(catalog, new Approval(captain, vehicle.Id, approved)), clock);
                var zones = new ZoneRepository(db);
                var maps = new FareGeographyService(io, zones, io);
                var estimates = new FleetGeographyService(new TrackingRepository(db), zones, io,
                    new LocationAcceptancePolicy(TimeSpan.FromMinutes(1), TimeSpan.Zero, 50), clock);
                var resolver = new CoordinatedFareContextResolver(maps, fleet, estimates, clock);
                var pricing = new PricingService(new PricingRepository(db), work, clock, zoneGuard: ZoneGuard(db), fleetGuard: new PricingFleetCommitGuard(db, fleet));
                var command = new FareQuoteCommand(pricing, new IdempotentCommand(db, work, clock));
                return await command.ExecuteAsync(rider, key, request, async ct =>
                {
                    var resolved = await resolver.ResolveAsync(rider, request, 2, false,
                        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), 20, ct);
                    return new VerifiedQuoteInput(resolved.Fare, resolved.CategoryName,
                        resolved.PickupEtaMinSeconds, resolved.PickupEtaMaxSeconds);
                }, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), default);
            }
            var key = Guid.NewGuid().ToString("N");
            var results = await Task.WhenAll(Issue(key, true), Issue(key, true));
            Assert.Equal(results[0], results[1]);
            Assert.Equal(new Money(490, "YER"), results[0].Amount);
            Assert.Equal(45, results[0].PickupEtaMinSeconds);
            Assert.Equal(45, results[0].PickupEtaMaxSeconds);
            Assert.Equal(category.Name, results[0].CategoryName);
            Assert.Equal(2, io.RouteCalls);
            Assert.Equal(results[0], await Issue(key, false)); // original response, not a new availability promise
            Assert.Equal(2, io.RouteCalls);
            var denied = await Assert.ThrowsAsync<AppFault>(() => Issue(Guid.NewGuid().ToString("N"), false));
            Assert.Equal(409, denied.Status);
            await using var verify = Context();
            var stored = Assert.Single(await verify.Set<StoredQuote>().AsNoTracking().Where(q => q.RiderId == rider.Id).ToListAsync());
            Assert.Equal(results[0].Id, stored.Id);
            Assert.Equal(zone.Id, stored.RouteEvidence!.PickupZoneId);
            Assert.Equal(category.Version, stored.RouteEvidence.CategoryVersion);
            var presentation = Assert.Single(await verify.Set<FareQuotePresentation>().AsNoTracking().ToListAsync());
            Assert.Equal(stored.Id,presentation.QuoteId);
            Assert.Equal(io.Pickup.Label,presentation.PickupLabel);
            Assert.Equal(io.Pickup.FormattedAddress,presentation.PickupAddress);
            Assert.Equal(io.Destination.Label,presentation.DestinationLabel);
            Assert.Equal(io.Destination.FormattedAddress,presentation.DestinationAddress);
            Assert.Equal(results[0].CategoryName,presentation.CategoryName);
            Assert.Equal(results[0].PickupEtaMinSeconds,presentation.PickupEtaMinSeconds);
            Assert.Equal(results[0].PickupEtaMaxSeconds,presentation.PickupEtaMaxSeconds);
            var tamper=await Assert.ThrowsAsync<PostgresException>(()=>verify.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE pricing.fare_quote_presentation SET \"PickupLabel\" = 'wrong' WHERE \"QuoteId\" = {stored.Id}"));
            Assert.Equal(PostgresErrorCodes.CheckViolation,tamper.SqlState);
            Assert.Equal(io.Pickup.Label,(await verify.Set<FareQuotePresentation>().AsNoTracking().SingleAsync()).PickupLabel);
            Assert.Equal(1, await verify.IdempotencyRecords.CountAsync(x => x.ActorId == rider.Id && x.OperationId == "quoteFare"));
        }
        finally
        {
            if (created)
            {
                await using var cleanup = Context();
                await cleanup.Database.EnsureDeletedAsync();
            }
        }
    }

    [PostgresFact]
    public Task MultiCategoryOptionsUseOneTripRouteAndActualFleetCatalog()=>RunCashJourney(false);

    [PostgresFact]
    public Task ReportedNoShowRequiresFreshPickupAfterWaitAndReleasesAssignment()=>RunCashJourney(true);

    [PostgresFact]
    public Task ReassignmentPreservesHistoryAndRequiresReplacementAcceptance()=>RunCashJourney(false,true);

    [PostgresFact]
    public Task CouponIsFundedByTheCompanyFromBookingToSettlement()=>RunCashJourney(false,coupon:true);

    private async Task RunCashJourney(bool reportNoShow,bool reassign=false,bool coupon=false)
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_prc_options_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        async Task<string[]> Notices(Guid to,Guid trip)
        {
            await using var db=Context();
            var titles=await db.Set<Nuqla.Domain.Support.RecipientNotice>().Where(n=>n.RecipientId==to&&n.ResourceId==trip).Select(n=>n.Title).ToListAsync();
            return titles.Order(StringComparer.Ordinal).ToArray();
        }
        var now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        var clock = new TestClock { Now = now };
        var rider = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var zone = new ServiceZone(Guid.NewGuid(), Guid.NewGuid(), "Qualification zone",
            [new(-48, -126), new(-48, -125), new(-47, -125), new(-47, -126)], true, 10000);
        var point = new GeoCoordinate(-47.31, -125.21);
        var io = new ControlledProvider(now, point);
        var request = new FareRequest(io.Pickup, io.Destination);
        var a = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var b = new FleetCategory(Guid.NewGuid(), "Large", 6, true, null);
        var empty = new FleetCategory(Guid.NewGuid(), "Unavailable", 4, true, null);
        var approved = new Dictionary<Guid, Guid>();
        var documents=new DocumentRequirements(Guid.NewGuid(),1,["id"],["vehicle"]);
        var reviewer=new UserAccount(Guid.NewGuid(),"admin:fare-review","control",now);
        var operatorAccount=new UserAccount(Guid.NewGuid(),"admin:trip-operator","control",now);
        operatorAccount.SetPermissions(["trp-01.listTrips","trp-01.getTrip","cap-01.listCaptains","cap-01.listCaptainDocuments",..(reassign?new[]{"dsp-01.reassignTrip","dsp-01.listDispatchCandidates","trp-02.quoteCancellation","trp-01.transitionTrip"}:Array.Empty<string>())]);

        var created = false;
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                created = true;
                await DatabaseMigrator.MigrateAsync(db);
                await using var tx = await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey, default);
                db.AddRange(a, b, empty, reviewer,operatorAccount);
                var riderAccount=new UserAccount(rider.Id, IdentityTestHost.Phone(), "rider", now);
                riderAccount.UpdateProfile("Verified rider",null,null);
                db.Add(riderAccount);
                new ZoneRepository(db).Add(zone);
                foreach (var category in new[] { a, b })
                {
                    var captain = Guid.NewGuid();
                    var vehicle = new RegisteredVehicle(Guid.NewGuid(), captain, category,
                        "Make", "Model", "Test", "White", category.Seats, 2020);
                    vehicle.Review(1, true, category, true);
                    var duty = new CaptainDuty(captain);
                    duty.GoOnline(1, true, vehicle.Eligibility(category, true), now);
                    approved.Add(captain, vehicle.Id);
                    var captainAccount=new UserAccount(captain,IdentityTestHost.Phone(),"captain",now);
                    captainAccount.UpdateProfile("Verified captain",null,null);
                    db.AddRange(vehicle, new FleetDutyRecord(duty),captainAccount,
                        new FareTariff(Guid.NewGuid(), zone.Id, category.Id, 1,
                            category == a ? 100 : 200, category == a ? 200 : 300, 60,
                            0, 30, 15000, 1250, now, true));
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT pg_advisory_xact_lock(hashtextextended({TrackingTransaction.LockKey(captain)}, 0))");
                    await new TrackingRepository(db).StoreLatestAsync(captain, new(point, now, 5, 1), default);
                }
                await db.SaveChangesAsync();
                var reviews=new CaptainReviewStore(db,documents,clock);
                foreach(var (captain,vehicle) in approved)
                {
                    var identityDoc=Guid.NewGuid();var vehicleDoc=Guid.NewGuid();
                    await reviews.StageSubmissionAsync(new DocumentReview(identityDoc,captain,null,null,"id",
                        Guid.NewGuid(),now,now.AddHours(1)),default);
                    await db.SaveChangesAsync();
                    await reviews.StageDecisionAsync(captain,identityDoc,1,true,false,reviewer.Id,Guid.NewGuid(),null,default);
                    await db.SaveChangesAsync();
                    await reviews.StageSubmissionAsync(new DocumentReview(vehicleDoc,captain,vehicle,1,"vehicle",
                        Guid.NewGuid(),now,now.AddHours(1)),default);
                    await db.SaveChangesAsync();
                    await reviews.StageDecisionAsync(captain,vehicleDoc,1,true,false,reviewer.Id,Guid.NewGuid(),null,default);
                    await db.SaveChangesAsync();
                    var evidence=(await reviews.CaptainAsync(captain,default))!;
                    await reviews.StageCaptainApprovalAsync(captain,evidence.ReviewVersion,reviewer.Id,Guid.NewGuid(),default);
                    await db.SaveChangesAsync();
                }
                await tx.CommitAsync(default);
            }
            // Use the opt-in HTTP composition on the actual migrated database.
            // External road and product policy are controlled; review eligibility uses persisted CAP evidence.
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            // Use the same composition as the actual Program. Only the
            // external provider and counted product-policy test double are
            // replaced; all persistence and eligibility are real.
            var configuration=global::RouteRegistrationTests.QualificationSettings();
            configuration["ConnectionStrings:Nuqla"]=cs.ConnectionString;
            configuration["CashCycle:DocumentPolicyId"]=documents.Id.ToString();
            configuration["CashCycle:DocumentPolicyVersion"]=documents.Version.ToString();
            configuration["CashCycle:LocationMaximumAgeSeconds"]="60";
            if(reportNoShow)
            {
                configuration["CashCycle:EnableReportedNoShow"]="true";
                configuration["CashCycle:NoShowPolicyId"]=Guid.NewGuid().ToString();
                configuration["CashCycle:NoShowPolicyVersion"]="1";
                configuration["CashCycle:NoShowMinimumWaitSeconds"]="120";
            }

            if(reassign)
            {
                configuration["CashCycle:EnableReassignment"]="true";
                configuration["CashCycle:ReassignmentPolicyId"]=Guid.NewGuid().ToString();
                configuration["CashCycle:ReassignmentPolicyVersion"]="1";
                configuration["CashCycle:MaximumReassignments"]="2";
                configuration["CashCycle:ReassignmentReasons:0"]="captain_unavailable";
            }
            if(coupon)Promotions.CouponJourneyChecks.Configure(configuration);
            builder.Configuration.AddInMemoryCollection(configuration);
            builder.AddNuqla();
            Nuqla.Api.Messaging.MessagingComposition.AddTripNotices(builder.Services);
            builder.Services.AddFleetCatalog();
            builder.Services.AddScoped<Nuqla.Infrastructure.Trips.CashConfirmationService>();
            builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>();
            builder.Services.RemoveAll<TimeProvider>();
            builder.Services.AddSingleton<TimeProvider>(clock);
            var qualification=CashCycleComposition.Configure(builder);
            Assert.True(qualification.Trips&&qualification.Finance);
            builder.Services.RemoveAll<ILocationProvider>();
            builder.Services.AddSingleton<ILocationProvider>(io);
            builder.Services.RemoveAll<IRoadRouteProvider>();
            builder.Services.AddSingleton<IRoadRouteProvider>(io);
            builder.Services.RemoveAll<IRoadGeometryProvider>();
            builder.Services.AddSingleton<IRoadGeometryProvider>(io);
            var policy=new ControlledPolicy();
            builder.Services.RemoveAll<IFareRequestPolicyAuthority>();
            builder.Services.AddSingleton<IFareRequestPolicyAuthority>(policy);
            var limits=new FareRequestLimits(TimeSpan.FromMinutes(5),TimeSpan.FromMinutes(1),TimeSpan.FromMinutes(1),20,10);
            Assert.Throws<InvalidOperationException>(()=>builder.Services.AddVerifiedFareRequests(limits));
            Assert.Throws<InvalidOperationException>(()=>builder.Services.AddCashTripBooking());
            Assert.Throws<InvalidOperationException>(()=>builder.Services.AddVerifiedDispatch(new DispatchBatchPolicy(
                new DispatchIssuancePolicy(TimeSpan.FromMinutes(1),limits.PresenceLimit,20),2,MaximumRenewalsPerCaptain:1)));
            await using var app=builder.Build();
            app.UseExceptionHandler();
            app.UseRouting();
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();
            app.MapCashConfirmation();
            app.MapTripRead();
            qualification.Map(app);
            await app.StartAsync();
            string token, captainToken, otherCaptainToken,operatorToken;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
                token = sessions.Create(await db.Set<UserAccount>().SingleAsync(x => x.Id == rider.Id)).AccessToken;
                var captainId = approved.Keys.First();
                captainToken = sessions.Create(await db.Set<UserAccount>().SingleAsync(x => x.Id == captainId)).AccessToken;
                var otherCaptainId=approved.Keys.Last();
                otherCaptainToken=sessions.Create(await db.Set<UserAccount>().SingleAsync(x=>x.Id==otherCaptainId)).AccessToken;
                operatorToken=sessions.Create(await db.Set<UserAccount>().SingleAsync(x=>x.Id==operatorAccount.Id)).AccessToken;
                await db.SaveChangesAsync();
            }
            using var client = app.GetTestClient();
            async Task<HttpResponseMessage> CaptainState(string bearer,Availability? availability=null,long? version=null)
            {
                using var msg=new HttpRequestMessage(availability is null?HttpMethod.Get:HttpMethod.Put,
                    availability is null?"/api/v1/captains/me":"/api/v1/captains/me/availability");
                msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                if(availability is not null)msg.Content=JsonContent.Create(availability);
                if(version is {} v)msg.Headers.TryAddWithoutValidation("If-Match",$"\"{v}\"");
                return await client.SendAsync(msg);
            }
            var captainWire=WireValidator.FromEmbeddedContract();
            using(var forbidden=await CaptainState(token))Assert.Equal(HttpStatusCode.Forbidden,forbidden.StatusCode);
            using var captainState=await CaptainState(captainToken);
            captainState.EnsureSuccessStatusCode();
            var initialCaptain=captainWire.Decode<Captain>(await captainState.Content.ReadAsStringAsync());
            Assert.Equal("approved",initialCaptain.Status);Assert.Equal("online",initialCaptain.Availability);
            Assert.Equal(1,initialCaptain.Version);
            using var offlineResponse=await CaptainState(captainToken,new Availability("offline"),initialCaptain.Version);
            offlineResponse.EnsureSuccessStatusCode();
            var offline=captainWire.Decode<Captain>(await offlineResponse.Content.ReadAsStringAsync());
            Assert.Equal("offline",offline.Availability);Assert.Equal(2,offline.Version);
            using(var stale=await CaptainState(captainToken,new Availability("online"),initialCaptain.Version))
                Assert.Equal(HttpStatusCode.PreconditionFailed,stale.StatusCode);
            using var onlineResponse=await CaptainState(captainToken,new Availability("online"),offline.Version);
            onlineResponse.EnsureSuccessStatusCode();
            var online=captainWire.Decode<Captain>(await onlineResponse.Content.ReadAsStringAsync());
            Assert.Equal("online",online.Availability);Assert.Equal(3,online.Version);
            using(var repeated=await CaptainState(captainToken))
            {
                repeated.EnsureSuccessStatusCode();
                Assert.Equal(online,captainWire.Decode<Captain>(await repeated.Content.ReadAsStringAsync()));
            }
            // A profile change invalidates the composite projection, even
            // though it is not a duty mutation and duty revision stays fixed.
            await using(var identity=Context())
            {
                var account=await identity.Set<UserAccount>().SingleAsync(a=>a.Id==online.Id);
                account.UpdateProfile("Verified captain",null,null);await identity.SaveChangesAsync();
            }
            using(var obsolete=await CaptainState(captainToken,new Availability("offline"),online.Version))
                Assert.Equal(HttpStatusCode.PreconditionFailed,obsolete.StatusCode);
            using(var refreshed=await CaptainState(captainToken))
            {
                refreshed.EnsureSuccessStatusCode();
                Assert.Equal(4,captainWire.Decode<Captain>(await refreshed.Content.ReadAsStringAsync()).Version);
            }
            async Task<HttpResponseMessage> Post(string path, FareRequest payload, string? bearer, string? key = null)
            {
                using var msg = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
                if (bearer is not null) msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
                if (key is not null) msg.Headers.Add("Idempotency-Key", key);
                return await client.SendAsync(msg);
            }
            const string quotePath = "/api/v1/fare-quotes";
            const string optionsPath = quotePath + "/options";
            using (var anonymous = await Post(optionsPath, request, null))
                Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            using (var wrongRole = await Post(optionsPath, request, captainToken))
                Assert.Equal(HttpStatusCode.Forbidden, wrongRole.StatusCode);
            // The single quote no app asks for yet answers only a rider too.
            using (var anonymous = await Post(quotePath, request, null))
                Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            using (var wrongRole = await Post(quotePath, request, captainToken))
                Assert.Equal(HttpStatusCode.Forbidden, wrongRole.StatusCode);
            Assert.Equal(0, io.RouteCalls);
            var wire = WireValidator.FromEmbeddedContract();
            async Task<FareOptions> Issue(FareRequest payload)
            {
                using var response = await Post(optionsPath, payload, token);
                response.EnsureSuccessStatusCode();
                Assert.True(response.Headers.CacheControl?.NoStore);
                return wire.Decode<FareOptions>(await response.Content.ReadAsStringAsync());
            }
            var result = await Issue(request);
            Assert.Equal(2, result.Quotes.Count);
            Assert.Equal(490, result.Quotes.Single(q => q.CategoryId == a.Id).Amount.MinorUnits);
            Assert.Equal(740, result.Quotes.Single(q => q.CategoryId == b.Id).Amount.MinorUnits);
            Assert.All(result.Quotes, q => Assert.Equal(45, q.PickupEtaMinSeconds));
            Assert.Equal(1, io.TripRouteCalls);
            Assert.Equal(3, io.RouteCalls); // one trip route plus one pickup route per available category
            Assert.Empty((await Issue(request with { CategoryId = empty.Id })).Quotes);
            await using var verify = Context();
            var stored = await verify.Set<StoredQuote>().AsNoTracking().Where(q => q.RiderId == rider.Id).ToListAsync();
            Assert.Equal(2, stored.Count);
            Assert.Single(stored.Select(q => q.IssuedAt).Distinct());
            Assert.All(stored, q => Assert.Equal(zone.Id, q.RouteEvidence!.PickupZoneId));
            var presentations=await verify.Set<FareQuotePresentation>().AsNoTracking().ToListAsync();
            Assert.Equal(2,presentations.Count);
            Assert.Equal(stored.Select(q=>q.Id).Order(),presentations.Select(p=>p.QuoteId).Order());
            Assert.All(presentations,p=>Assert.Equal(io.Pickup.FormattedAddress,p.PickupAddress));

            var selected = request with { CategoryId = a.Id };
            using (var noKey = await Post(quotePath, selected, token))
                Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
            using (var refusedCoupon = await Post(quotePath, selected with { CouponCode = "TEST" }, token, Guid.NewGuid().ToString("N")))
                Assert.Equal(HttpStatusCode.Conflict, refusedCoupon.StatusCode);
            var key = Guid.NewGuid().ToString("N");
            using var quoteResponse = await Post(quotePath, selected, token, key);
            quoteResponse.EnsureSuccessStatusCode();
            Assert.True(quoteResponse.Headers.CacheControl?.NoStore);
            var quote = wire.Decode<WireQuote>(await quoteResponse.Content.ReadAsStringAsync());
            Assert.Equal(490, quote.Amount.MinorUnits);
            var calls = io.RouteCalls;
            var policyCalls = policy.Calls;
            using var replayResponse = await Post(quotePath, selected, token, key);
            replayResponse.EnsureSuccessStatusCode();
            Assert.Equal(quote, wire.Decode<WireQuote>(await replayResponse.Content.ReadAsStringAsync()));
            Assert.Equal(calls, io.RouteCalls);
            Assert.Equal(policyCalls, policy.Calls);
            using var mismatch = await Post(quotePath, selected with { CategoryId = b.Id }, token, key);
            Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
            Assert.Equal(3, await verify.Set<StoredQuote>().CountAsync(q => q.RiderId == rider.Id));
            Assert.Equal(1, await verify.IdempotencyRecords.CountAsync(r => r.ActorId == rider.Id && r.OperationId == "quoteFare"));
            // MAP failure is a temporary dependency fault, not an empty fleet.
            // The canonical 503 Problem must never commit a partial quote or replay.
            var unavailableKey = Guid.NewGuid().ToString("N");
            io.Unavailable = true;
            using (var failedOptions = await Post(optionsPath, request, token))
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, failedOptions.StatusCode);
                Assert.Equal("maps_unavailable", wire.Decode<Problem>(await failedOptions.Content.ReadAsStringAsync()).Code);
                Assert.True(failedOptions.Headers.CacheControl?.NoStore);
            }
            using (var failedQuote = await Post(quotePath, selected, token, unavailableKey))
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, failedQuote.StatusCode);
                Assert.Equal("maps_unavailable", wire.Decode<Problem>(await failedQuote.Content.ReadAsStringAsync()).Code);
                Assert.True(failedQuote.Headers.CacheControl?.NoStore);
            }
            Assert.Equal(3, await verify.Set<StoredQuote>().CountAsync(q => q.RiderId == rider.Id));
            Assert.Equal(1, await verify.IdempotencyRecords.CountAsync(r => r.ActorId == rider.Id && r.OperationId == "quoteFare"));
            io.Unavailable = false;
            WireQuote recoveredQuote;
            using (var recovered = await Post(quotePath, selected, token, unavailableKey))
            {
                recovered.EnsureSuccessStatusCode();
                recoveredQuote=wire.Decode<WireQuote>(await recovered.Content.ReadAsStringAsync());
                Assert.Equal(490,recoveredQuote.Amount.MinorUnits);
            }
            Assert.Equal(4, await verify.Set<StoredQuote>().CountAsync(q => q.RiderId == rider.Id));
            Assert.Equal(2, await verify.IdempotencyRecords.CountAsync(r => r.ActorId == rider.Id && r.OperationId == "quoteFare"));
            // Complete the real quote->cash booking transaction through HTTP.
            var booking=new BookingRequest(quote.Id,InitialCashPolicy.MethodId,io.Pickup,io.Destination);
            if(coupon)
            {
                await Promotions.CouponJourneyChecks.OfferAsync(app.Services,client,token,quote,now,
                    changed=>Book(booking with{CouponCode=changed.Code,CouponDiscount=changed.Discount},Guid.NewGuid().ToString("N"),token));
                booking=booking with{CouponCode=Promotions.CouponJourneyChecks.Code,CouponDiscount=new(98,"YER")};
            }
            async Task<HttpResponseMessage> Book(BookingRequest payload,string requestKey,string bearer)
            {
                using var msg=new HttpRequestMessage(HttpMethod.Post,"/api/v1/trips"){Content=JsonContent.Create(payload)};
                msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                msg.Headers.Add("Idempotency-Key",requestKey);
                return await client.SendAsync(msg);
            }
            var bookingKey=Guid.NewGuid().ToString("N");
            using(var wrong=await Book(booking,bookingKey,captainToken))
                Assert.Equal(HttpStatusCode.Forbidden,wrong.StatusCode);
            using(var mismatchBooking=await Book(booking with{Pickup=io.Destination},bookingKey,token))
                Assert.Equal(HttpStatusCode.Conflict,mismatchBooking.StatusCode);
            io.Unavailable=true;
            using(var outage=await Book(booking,bookingKey,token))
                Assert.Equal(HttpStatusCode.ServiceUnavailable,outage.StatusCode);
            Assert.Empty(await verify.Set<TripLifecycle>().ToListAsync());
            Assert.Null((await verify.Set<StoredQuote>().AsNoTracking().SingleAsync(q=>q.Id==quote.Id)).ConsumedBookingId);
            io.Unavailable=false;
            var responses=await Task.WhenAll(Book(booking,bookingKey,token),Book(booking,bookingKey,token));
            Assert.All(responses,r=>Assert.Equal(HttpStatusCode.OK,r.StatusCode));
            var trip=wire.Decode<Trip>(await responses[0].Content.ReadAsStringAsync());
            var replayTrip=wire.Decode<Trip>(await responses[1].Content.ReadAsStringAsync());
            Assert.Equal(trip.Id,replayTrip.Id);
            Assert.Equal("searching",trip.Status);
            Assert.Equal("pending",trip.PaymentStatus);
            Assert.Equal("Verified rider",trip.Rider.DisplayName);
            Assert.Equal(io.Pickup,trip.Pickup);
            Assert.Equal(quote,trip.Quote);
            Assert.Null(trip.CaptainId);
            Assert.Equal("\"1\"",responses[0].Headers.ETag?.Tag);
            Assert.Equal(trip.Id,(await verify.Set<StoredQuote>().AsNoTracking().SingleAsync(q=>q.Id==quote.Id)).ConsumedBookingId);
            Assert.Single(await verify.Set<TripLifecycle>().AsNoTracking().ToListAsync());
            Assert.Equal(1,await verify.IdempotencyRecords.CountAsync(r=>r.OperationId=="bookTrip"));
            var beforeReplay=io.RouteCalls;
            io.Unavailable=true;
            using(var replayBooking=await Book(booking,bookingKey,token))
            {
                replayBooking.EnsureSuccessStatusCode();
                Assert.Equal(trip.Id,wire.Decode<Trip>(await replayBooking.Content.ReadAsStringAsync()).Id);
            }
            Assert.Equal(beforeReplay,io.RouteCalls);
            io.Unavailable=false;
            using(var keyMismatch=await Book(booking with{QuoteId=result.Quotes[0].Id},bookingKey,token))
                Assert.Equal(HttpStatusCode.Conflict,keyMismatch.StatusCode);
            using(var active=await Book(booking with{QuoteId=result.Quotes[0].Id},Guid.NewGuid().ToString("N"),token))
            {
                Assert.Equal(HttpStatusCode.Conflict,active.StatusCode);
                Assert.Equal("active_trip_exists",wire.Decode<Problem>(await active.Content.ReadAsStringAsync()).Code);
            }
            Assert.Null((await verify.Set<StoredQuote>().AsNoTracking().SingleAsync(q=>q.Id==result.Quotes[0].Id)).ConsumedBookingId);
            Assert.Single(await verify.Set<TripLifecycle>().AsNoTracking().ToListAsync());
            // Actual bounded dispatch worker creates persisted provider
            // metrics. Independent concurrent workers cannot duplicate offers.
            async Task<DispatchSweepService.Batch> Sweep(Guid tripId)
            {
                await using var scope=app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<DispatchSweepService>()
                    .IssuePageAsync(tripId,null,default);
            }
            // Run the actual scheduler step (without enabling an
            // uncontrolled timer in the deterministic HTTP fixture).
            async Task<DispatchCycleRunner.Step> Cycle(DispatchCycleRunner.Cursor cursor)
            {
                await using var scope=app.Services.CreateAsyncScope();
                var cycle=new DispatchCycleRunner(scope.ServiceProvider.GetRequiredService<NuqlaDbContext>(),
                    clock,scope.ServiceProvider.GetRequiredService<DispatchSweepService>());
                return await cycle.RunStepAsync(cursor,default);
            }
            // The stored rules apply: a captain outside the search radius gets no offer, and no price promises that car.
            async Task<int> Near()
            {
                await using var scope=app.Services.CreateAsyncScope();
                return (await scope.ServiceProvider.GetRequiredService<IFareCandidateDiscovery>().ReadAsync((await verify.Set<TripLifecycle>().AsNoTracking().SingleAsync()).CategoryId,1,
                    new(io.Pickup.Point.Latitude,io.Pickup.Point.Longitude),100,TimeSpan.FromMinutes(5),default)).Candidates.Count;
            }
            await using(var db=Context())
            {
                db.Add(new DispatchRuleSet(DispatchRuleValues.Initial(59,2),clock.GetUtcNow(),2));
                await db.SaveChangesAsync();
                await db.Database.ExecuteSqlRawAsync("UPDATE geography.captain_locations SET \"Latitude\"=\"Latitude\"+0.06");
                Assert.Equal(0,(await Sweep(trip.Id)).Issued);
                Assert.Equal(0,await Near());
                await db.Database.ExecuteSqlRawAsync("UPDATE geography.captain_locations SET \"Latitude\"=\"Latitude\"-0.06");
                Assert.Equal(1,await Near());
            }
            // A captain on the way home gets only trips that bring them closer, and nobody else learns the place.
            async Task<HttpResponseMessage> GoHome(GeoPoint place,DateTimeOffset until,bool enabled,long version,string? bearer=null)
            {
                using var msg=new HttpRequestMessage(HttpMethod.Put,"/api/v1/captains/me/homeward-mode"){Content=JsonContent.Create(new HomewardMode(place,until,enabled))};
                msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer??captainToken);
                msg.Headers.TryAddWithoutValidation("If-Match",$"\"{version}\"");
                return await client.SendAsync(msg);
            }
            async Task<Captain> Me()
            {
                using var response=await CaptainState(captainToken);
                response.EnsureSuccessStatusCode();
                return captainWire.Decode<Captain>(await response.Content.ReadAsStringAsync());
            }
            var away=new GeoPoint(2*io.Pickup.Point.Latitude-io.Destination.Point.Latitude,2*io.Pickup.Point.Longitude-io.Destination.Point.Longitude);
            var homeBy=clock.GetUtcNow().AddHours(2);
            using(var foreign=await GoHome(away,homeBy,true,1,token))Assert.Equal(HttpStatusCode.Forbidden,foreign.StatusCode);
            using(var late=await GoHome(away,clock.GetUtcNow().AddHours(13),true,(await Me()).Version))Assert.Equal(HttpStatusCode.BadRequest,late.StatusCode);
            using(var stale=await GoHome(away,homeBy,true,(await Me()).Version+1))Assert.Equal(HttpStatusCode.PreconditionFailed,stale.StatusCode);
            using(var set=await GoHome(away,homeBy,true,(await Me()).Version))set.EnsureSuccessStatusCode();
            Assert.Equal(away,(await Me()).Homeward!.Destination);
            Assert.Equal(0,(await Sweep(trip.Id)).Issued);
            using(var off=await GoHome(away,homeBy,false,(await Me()).Version))off.EnsureSuccessStatusCode();
            Assert.Null((await Me()).Homeward);
            using(var set=await GoHome(io.Destination.Point,homeBy,true,(await Me()).Version))set.EnsureSuccessStatusCode();
            var sweep=await Task.WhenAll(Cycle(new()),Cycle(new()));
            Assert.Equal(1,sweep.Sum(x=>x.Issued));
            Assert.All(sweep,s=>{Assert.False(s.Wrapped);Assert.Equal(trip.Id,s.Next.AfterTrip);});
            Assert.True((await Cycle(sweep[0].Next)).Wrapped);
            Assert.Equal(0,(await Sweep(trip.Id)).Issued);
            var pending=await verify.Set<DispatchOffer>().AsNoTracking().SingleAsync();
            Assert.Equal(700,pending.PickupDistanceMeters);
            Assert.Equal(TimeSpan.FromSeconds(59),pending.ExpiresAt-pending.IssuedAt);
            Assert.Equal(45,pending.PickupEtaSeconds);
            var immutableMetrics=await Assert.ThrowsAsync<PostgresException>(()=>verify.Database.ExecuteSqlRawAsync(
                "UPDATE dispatch.offers SET \"PickupEtaSeconds\"=99"));
            Assert.Equal(PostgresErrorCodes.CheckViolation,immutableMetrics.SqlState);
            async Task<HttpResponseMessage> Offers(string bearer,string suffix="")
            {
                using var msg=new HttpRequestMessage(HttpMethod.Get,"/api/v1/offers"+suffix);
                msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                return await client.SendAsync(msg);
            }
            async Task<HttpResponseMessage> RespondOffer(Guid id,string action,string bearer,string key,
                long version=1,Reason? reason=null)
            {
                using var msg=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/offers/{id}/{action}");
                if(reason is not null)msg.Content=JsonContent.Create(reason);
                msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                msg.Headers.Add("Idempotency-Key",key);
                msg.Headers.TryAddWithoutValidation("If-Match",$"\"{version}\"");
                return await client.SendAsync(msg);
            }
            using(var list=await Offers(captainToken))
            {
                list.EnsureSuccessStatusCode();
                var offer=Assert.Single(wire.Decode<TripOfferPage>(await list.Content.ReadAsStringAsync()).Items);
                Assert.Equal(pending.Id,offer.Id);
                Assert.Equal(io.Pickup,offer.Pickup);
                Assert.Equal(io.Destination,offer.Destination);
                Assert.Equal(700,offer.PickupDistanceMeters);Assert.Equal(45,offer.PickupEtaSeconds);
                Assert.Equal("Economy",offer.CategoryName);
            }
            using(var others=await Offers(otherCaptainToken))
            {
                others.EnsureSuccessStatusCode();
                Assert.Empty(wire.Decode<TripOfferPage>(await others.Content.ReadAsStringAsync()).Items);
            }
            using(var riderOffers=await Offers(token))Assert.Equal(HttpStatusCode.Forbidden,riderOffers.StatusCode);
            using(var foreignCursor=await Offers(otherCaptainToken,"?cursor="+pending.Id.ToString("N")))
                Assert.Equal(HttpStatusCode.BadRequest,foreignCursor.StatusCode);
            using(var foreignAccept=await RespondOffer(pending.Id,"accept",otherCaptainToken,Guid.NewGuid().ToString("N")))
                Assert.Equal(HttpStatusCode.NotFound,foreignAccept.StatusCode);
            using(var foreignReject=await RespondOffer(pending.Id,"reject",otherCaptainToken,Guid.NewGuid().ToString("N"),reason:new("busy")))
                Assert.Equal(HttpStatusCode.NotFound,foreignReject.StatusCode);
            var cancelPath=$"/api/v1/trips/{trip.Id}";
            async Task<HttpResponseMessage> CancelRequest(string path,object payload,string bearer,string? key=null)
            {
                using var msg=new HttpRequestMessage(HttpMethod.Post,cancelPath+path){Content=JsonContent.Create(payload)};
                msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                if(key is not null)
                {
                    msg.Headers.Add("Idempotency-Key",key);
                    msg.Headers.TryAddWithoutValidation("If-Match","\"1\"");
                }
                return await client.SendAsync(msg);
            }
            using(var deniedCancel=await CancelRequest("/cancellation-quote",new CancellationRequest("changed"),captainToken))
                Assert.Equal(HttpStatusCode.NotFound,deniedCancel.StatusCode);
            using(var invalidReason=await CancelRequest("/cancellation-quote",new CancellationRequest("unapproved"),token))
                Assert.Equal(HttpStatusCode.BadRequest,invalidReason.StatusCode);
            using var cancelQuoteResponse=await CancelRequest("/cancellation-quote",new CancellationRequest("changed"),token);
            cancelQuoteResponse.EnsureSuccessStatusCode();
            var cancellation=wire.Decode<CancellationQuote>(await cancelQuoteResponse.Content.ReadAsStringAsync());
            Assert.Equal(0,cancellation.Fee.MinorUnits);
            var cancelAction=new TripAction("cancel","changed",CancellationQuoteId:cancellation.Id);
            var cancellationKey=Guid.NewGuid().ToString("N");
            using var cancelledResponse=await CancelRequest("/actions",cancelAction,token,cancellationKey);
            cancelledResponse.EnsureSuccessStatusCode();
            var cancelledTrip=wire.Decode<Trip>(await cancelledResponse.Content.ReadAsStringAsync());
            Assert.Equal("cancelled",cancelledTrip.Status);
            Assert.Equal(2,cancelledTrip.Version);
            Assert.Equal("changed",cancelledTrip.CancellationReasonCode);
            using var cancelReplay=await CancelRequest("/actions",cancelAction,token,cancellationKey);
            cancelReplay.EnsureSuccessStatusCode();
            Assert.Equal(cancelledTrip.Id,wire.Decode<Trip>(await cancelReplay.Content.ReadAsStringAsync()).Id);
            Assert.Equal(DispatchOfferState.Superseded,(await verify.Set<DispatchOffer>().AsNoTracking().SingleAsync()).State);
            Assert.Equal(TripLifecycleStatus.Cancelled,(await verify.Set<TripLifecycle>().AsNoTracking().SingleAsync()).Status);
            var tamper=await Assert.ThrowsAsync<PostgresException>(()=>verify.Database.ExecuteSqlRawAsync(
                "UPDATE trips.cancellation_quotes SET \"PolicyVersion\"=2"));
            Assert.Equal(PostgresErrorCodes.CheckViolation,tamper.SqlState);
            // The next real booking exercises public acceptance after the
            // cancelled trip freed the rider. No sample offer or route.
            Trip nextTrip;
            using(var nextBooking=await Book(booking with{QuoteId=result.Quotes.Single(q=>q.CategoryId==a.Id).Id},
                Guid.NewGuid().ToString("N"),token))
            {
                nextBooking.EnsureSuccessStatusCode();
                nextTrip=wire.Decode<Trip>(await nextBooking.Content.ReadAsStringAsync());
            }
            Assert.Equal(2,await verify.Set<TripLifecycle>().CountAsync());
            Assert.Equal(1,(await Sweep(nextTrip.Id)).Issued);
            var originalOffer=await verify.Set<DispatchOffer>().AsNoTracking().SingleAsync(o=>o.TripId==nextTrip.Id);
            async Task<long> Duty(Action<CaptainDuty> change,LocationObservation? fix=null,Guid? who=null)
            {
                var captainId=who??originalOffer.CaptainId;
                await using var update=Context();
                await using var tx=await new EfUnitOfWork(update).BeginAsync(FleetTransaction.LockKey,default);
                var dutyStore=new EfFleetDutyStore(update);
                var duty=await dutyStore.LoadAsync(captainId,default);
                var before=duty.Snapshot.Version;
                change(duty);
                await dutyStore.StageAsync(duty,before,default);
                await update.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({TrackingTransaction.LockKey(captainId)},0))");
                if(fix is not null)await new TrackingRepository(update).StoreLatestAsync(captainId,fix,default);
                await tx.CommitAsync(default);
                return duty.Snapshot.Version;
            }
            // The phone reports its place every few seconds. That alone must never
            // hide a waiting offer or use up its renewals: the captain would miss the trip.
            for(var beat=0;beat<4;beat++)
            {
                await Duty(d=>d.Heartbeat(d.Snapshot.Version,clock.GetUtcNow()),beat==0?new(point,now,5,2):null);
                using var kept=await Offers(captainToken);
                kept.EnsureSuccessStatusCode();
                Assert.Equal(originalOffer.Id,Assert.Single(wire.Decode<TripOfferPage>(await kept.Content.ReadAsStringAsync()).Items).Id);
                Assert.Equal(0,(await Sweep(nextTrip.Id)).Issued);
            }
            // A real change of duty while the offer is pending: old evidence must not
            // be accepted, and bounded renewal must not extend the original deadline.
            var changedDuty=await Duty(d=>d.SetHomeward(d.Snapshot.Version,null,clock.GetUtcNow()));
            using(var hidden=await Offers(captainToken))
            {
                hidden.EnsureSuccessStatusCode();
                Assert.Empty(wire.Decode<TripOfferPage>(await hidden.Content.ReadAsStringAsync()).Items);
            }
            using(var obsolete=await RespondOffer(originalOffer.Id,"accept",captainToken,Guid.NewGuid().ToString("N")))
                Assert.Equal(HttpStatusCode.Conflict,obsolete.StatusCode);
            var renewals=await Task.WhenAll(Sweep(nextTrip.Id),Sweep(nextTrip.Id));
            Assert.Equal(1,renewals.Sum(x=>x.Issued));
            var renewedRows=await verify.Set<DispatchOffer>().AsNoTracking().Where(o=>o.TripId==nextTrip.Id).ToListAsync();
            Assert.Equal(2,renewedRows.Count);
            Assert.Equal(DispatchOfferState.Superseded,renewedRows.Single(o=>o.Id==originalOffer.Id).State);
            var nextOffer=Assert.Single(renewedRows,o=>o.State==DispatchOfferState.Pending);
            Assert.NotEqual(originalOffer.Id,nextOffer.Id);
            Assert.Equal(originalOffer.ExpiresAt,nextOffer.ExpiresAt);
            Assert.Equal(changedDuty,nextOffer.DutyVersion);
            // Accepted below after the phone reported its place once more.
            await Duty(d=>d.Heartbeat(d.Snapshot.Version,clock.GetUtcNow()));
            Assert.Equal(0,(await Sweep(nextTrip.Id)).Issued);
            using(var updated=await Offers(captainToken))
            {
                updated.EnsureSuccessStatusCode();
                Assert.Equal(nextOffer.Id,Assert.Single(wire.Decode<TripOfferPage>(await updated.Content.ReadAsStringAsync()).Items).Id);
            }
            var acceptKey=Guid.NewGuid().ToString("N");
            using(var stale=await RespondOffer(nextOffer.Id,"accept",captainToken,acceptKey,2))
                Assert.Equal(HttpStatusCode.PreconditionFailed,stale.StatusCode);
            var accepts=await Task.WhenAll(RespondOffer(nextOffer.Id,"accept",captainToken,acceptKey),
                RespondOffer(nextOffer.Id,"accept",captainToken,acceptKey));
            Assert.All(accepts,x=>Assert.Equal(HttpStatusCode.OK,x.StatusCode));
            var assignment=wire.Decode<Trip>(await accepts[0].Content.ReadAsStringAsync());
            Assert.Equal(nextTrip.Id,assignment.Id);Assert.Equal("assigned",assignment.Status);
            Assert.Equal(approved.Keys.First(),assignment.CaptainId);
            Assert.Equal("Verified captain",assignment.Captain!.DisplayName);
            Assert.NotNull(assignment.Vehicle);
            Assert.Equal("Make",assignment.Vehicle.Make);Assert.Equal("Model",assignment.Vehicle.Model);
            Assert.Equal("Test",assignment.Vehicle.Plate);Assert.Equal("White",assignment.Vehicle.Color);
            var frozen=await verify.Set<TripAssignmentPresentation>().AsNoTracking().SingleAsync(p=>p.TripId==assignment.Id);
            Assert.Equal(nextOffer.Id,frozen.OfferId);Assert.Equal(approved[assignment.CaptainId!.Value],frozen.VehicleId);
            Assert.Equal(assignment.Vehicle,wire.Decode<Trip>(await accepts[1].Content.ReadAsStringAsync()).Vehicle);
            using(var readAssignment=new HttpRequestMessage(HttpMethod.Get,$"/api/v1/trips/{assignment.Id}"))
            {
                readAssignment.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
                using var response=await client.SendAsync(readAssignment);response.EnsureSuccessStatusCode();
                Assert.Equal(assignment.Vehicle,wire.Decode<Trip>(await response.Content.ReadAsStringAsync()).Vehicle);
            }
            async Task<HttpResponseMessage> Tracking(Guid trip,string suffix,string bearer)
            {
                using var message=new HttpRequestMessage(HttpMethod.Get,$"/api/v1/trips/{trip}/{suffix}");
                message.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                return await client.SendAsync(message);
            }
            // Actual participant, current assignment and stored accepted GPS.
            // Both location and road geometry must deny an unrelated captain.
            using(var location=await Tracking(assignment.Id,"location",token))
            {
                location.EnsureSuccessStatusCode();
                Assert.Equal("no-store",location.Headers.CacheControl!.ToString());
                var fix=wire.Decode<LocationUpdate>(await location.Content.ReadAsStringAsync());
                Assert.Equal(point.Latitude,fix.Point.Latitude);
                Assert.Equal(point.Longitude,fix.Point.Longitude);
                Assert.Equal(2,fix.Sequence);
            }
            using(var route=await Tracking(assignment.Id,"route",captainToken))
            {
                route.EnsureSuccessStatusCode();
                var remaining=wire.Decode<TripRoute>(await route.Content.ReadAsStringAsync());
                Assert.Equal(assignment.Id,remaining.TripId);Assert.Equal(assignment.Version,remaining.Version);
                Assert.Equal(io.Pickup.Point,remaining.Route.Points.Last());
            }
            using(var trackingDenied=await Tracking(assignment.Id,"location",otherCaptainToken))
                Assert.Equal(HttpStatusCode.NotFound,trackingDenied.StatusCode);
            using(var trackingDenied=await Tracking(assignment.Id,"route",otherCaptainToken))
                Assert.Equal(HttpStatusCode.NotFound,trackingDenied.StatusCode);
            using(var notAssigned=await Tracking(Guid.NewGuid(),"location",token))
                Assert.Equal(HttpStatusCode.NotFound,notAssigned.StatusCode);
            clock.Now=now.AddSeconds(61);
            try
            {
                using var staleLocation=await Tracking(assignment.Id,"location",token);
                Assert.Equal(HttpStatusCode.Conflict,staleLocation.StatusCode);
            }
            finally{clock.Now=now;}
            async Task<TripPage> OwnedTrips(string bearer,string query="")
            {
                using var msg=new HttpRequestMessage(HttpMethod.Get,"/api/v1/trips"+query);
                msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                using var response=await client.SendAsync(msg);
                response.EnsureSuccessStatusCode();
                return wire.Decode<TripPage>(await response.Content.ReadAsStringAsync());
            }
            Assert.Equal(assignment.Id,Assert.Single((await OwnedTrips(captainToken,"?status=assigned")).Items).Id);
            Assert.Empty((await OwnedTrips(otherCaptainToken,"?status=assigned")).Items);
            Assert.Equal(assignment.Vehicle,Assert.Single((await OwnedTrips(token,"?status=assigned")).Items).Vehicle);
            var first=await OwnedTrips(token,"?limit=1");
            Assert.Single(first.Items);Assert.NotNull(first.NextCursor);
            var second=await OwnedTrips(token,"?limit=1&cursor="+first.NextCursor);
            Assert.Single(second.Items);Assert.NotEqual(first.Items[0].Id,second.Items[0].Id);
            using(var foreignCursor=new HttpRequestMessage(HttpMethod.Get,"/api/v1/trips?cursor="+assignment.Id.ToString("N")))
            {
                foreignCursor.Headers.Authorization=new AuthenticationHeaderValue("Bearer",otherCaptainToken);
                using var cursorDenied=await client.SendAsync(foreignCursor);
                Assert.Equal(HttpStatusCode.BadRequest,cursorDenied.StatusCode);
            }
            // Actual control HTTP scope: an operation permission alone
            // does not authorize every trip, and list/detail grants differ.
            async Task<HttpResponseMessage> ControlRead(string suffix)
            {
                using var message=new HttpRequestMessage(HttpMethod.Get,"/api/v1/trips"+suffix);
                message.Headers.Authorization=new AuthenticationHeaderValue("Bearer",operatorToken);
                return await client.SendAsync(message);
            }
            Assert.Empty((await OwnedTrips(operatorToken)).Items);
            using(var ungranted=await ControlRead("/"+assignment.Id))
                Assert.Equal(HttpStatusCode.Forbidden,ungranted.StatusCode);
            await using(var grantDb=Context())
            {
                grantDb.Add(new ResourceGrant(operatorAccount.Id,"trp-01.listTrips","trip",assignment.Id,reviewer.Id,clock.Now));
                await grantDb.SaveChangesAsync();
            }
            var scopedPage=await OwnedTrips(operatorToken,"?limit=1");
            Assert.Equal(assignment.Id,Assert.Single(scopedPage.Items).Id);
            Assert.Null(scopedPage.NextCursor);
            using(var foreignControlCursor=await ControlRead("?cursor="+first.Items.Concat(second.Items).First(t=>t.Id!=assignment.Id).Id.ToString("N")))
                Assert.Equal(HttpStatusCode.BadRequest,foreignControlCursor.StatusCode);
            using(var listOnly=await ControlRead("/"+assignment.Id))
                Assert.Equal(HttpStatusCode.Forbidden,listOnly.StatusCode);
            await using(var grantDb=Context())
            {
                grantDb.Add(new ResourceGrant(operatorAccount.Id,"trp-01.getTrip","trip",assignment.Id,reviewer.Id,clock.Now));
                await grantDb.SaveChangesAsync();
            }
            using(var allowed=await ControlRead("/"+assignment.Id))
            {
                allowed.EnsureSuccessStatusCode();
                Assert.True(allowed.Headers.CacheControl?.NoStore);
                Assert.Equal(assignment.Id,wire.Decode<Trip>(await allowed.Content.ReadAsStringAsync()).Id);
            }
            await using(var grantDb=Context())
            {
                var exact=await grantDb.Set<ResourceGrant>().Where(g=>g.ActorId==operatorAccount.Id&&g.ResourceId==assignment.Id).ToListAsync();
                Assert.Equal(2,exact.Count);
                foreach(var item in exact)item.Revoke(reviewer.Id,item.Version,clock.Now);
                await grantDb.SaveChangesAsync();
            }
            using(var revokedDetail=await ControlRead("/"+assignment.Id))
                Assert.Equal(HttpStatusCode.Forbidden,revokedDetail.StatusCode);
            using(var revokedCursor=await ControlRead("?cursor="+assignment.Id.ToString("N")))
                Assert.Equal(HttpStatusCode.BadRequest,revokedCursor.StatusCode);
            Assert.Empty((await OwnedTrips(operatorToken)).Items);
            await VerifyCaptainDirectory();
            async Task VerifyCaptainDirectory()
            {
                async Task<HttpResponseMessage> Read(string suffix,string? bearer=null)
                {
                    using var message=new HttpRequestMessage(HttpMethod.Get,"/api/v1/captains"+suffix);
                    message.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer??operatorToken);
                    return await client.SendAsync(message);
                }
                async Task<CaptainPage> Captains(string query="")
                {
                    using var response=await Read(query);
                    response.EnsureSuccessStatusCode();
                    Assert.True(response.Headers.CacheControl?.NoStore);
                    return wire.Decode<CaptainPage>(await response.Content.ReadAsStringAsync());
                }
                async Task Expect(HttpStatusCode status,string suffix,string? bearer=null)
                {
                    using var response=await Read(suffix,bearer);
                    Assert.Equal(status,response.StatusCode);
                }
                var busy=assignment.CaptainId!.Value;
                var other=approved.Keys.Single(id=>id!=busy);
                var applicant=Guid.NewGuid();var rejected=Guid.NewGuid();var replacement=Guid.NewGuid();
                await using(var create=Context())
                await using(var tx=await new EfUnitOfWork(create).BeginAsync(FleetTransaction.LockKey,default))
                {
                    var account=new UserAccount(applicant,IdentityTestHost.Phone(),"captain",clock.Now.AddSeconds(1));
                    account.UpdateProfile("Pending applicant",null,null);
                    create.Add(account);
                    await create.SaveChangesAsync();
                    var reviews=new CaptainReviewStore(create,documents,clock);
                    await reviews.StageSubmissionAsync(new DocumentReview(rejected,applicant,null,null,"id",
                        Guid.NewGuid(),clock.Now,clock.Now.AddHours(1)),default);
                    await create.SaveChangesAsync();
                    await reviews.StageDecisionAsync(applicant,rejected,1,false,false,reviewer.Id,Guid.NewGuid(),"unclear",default);
                    await tx.CommitAsync(default);
                }
                // The operation permission alone grants no captain.
                Assert.Empty((await Captains()).Items);
                await Expect(HttpStatusCode.Forbidden,$"/{applicant}/documents");
                await Expect(HttpStatusCode.Forbidden,"",captainToken);
                await using(var grantDb=Context())
                {
                    foreach(var id in new[]{busy,applicant})
                        grantDb.Add(new ResourceGrant(operatorAccount.Id,"cap-01.listCaptains","captain",id,reviewer.Id,clock.Now));
                    await grantDb.SaveChangesAsync();
                }
                // Listing a captain does not authorize reading their documents.
                await Expect(HttpStatusCode.Forbidden,$"/{applicant}/documents");
                await Expect(HttpStatusCode.BadRequest,"?cursor="+other.ToString("N"));
                await Expect(HttpStatusCode.BadRequest,"?status=unknown");
                await Expect(HttpStatusCode.BadRequest,"?cityId="+Guid.Empty);
                var head=await Captains("?limit=1");
                Assert.Equal(busy,Assert.Single(head.Items).Id);Assert.NotNull(head.NextCursor);
                var tail=await Captains("?limit=1&cursor="+head.NextCursor);
                Assert.Equal(applicant,Assert.Single(tail.Items).Id);Assert.Null(tail.NextCursor);
                Assert.Equal(("approved","busy"),(head.Items[0].Status,head.Items[0].Availability));
                Assert.Equal(approved[busy],head.Items[0].Vehicle!.Id);
                Assert.Equal(("pending","offline"),(tail.Items[0].Status,tail.Items[0].Availability));
                Assert.Null(tail.Items[0].Vehicle);Assert.Null(tail.Items[0].Rating);
                // Control and the captain observe one projection revision.
                using(var own=await Read("/me",captainToken))
                    Assert.Equal(head.Items[0].Version,wire.Decode<Captain>(await own.Content.ReadAsStringAsync()).Version);
                foreach(var (query,expected) in new[]
                {
                    ("?status=approved",busy),("?status=pending",applicant),("?availability=busy",busy),
                    ("?availability=offline",applicant),("?documentStatus=rejected",applicant),
                    ("?documentStatus=approved",busy),("?categoryId="+head.Items[0].Vehicle!.CategoryId,busy),
                    ("?query=applicant",applicant)
                })Assert.Equal(expected,Assert.Single((await Captains(query)).Items).Id);
                foreach(var query in new[]{"?status=suspended","?status=rejected","?documentStatus=expired","?query=%25"})
                    Assert.Empty((await Captains(query)).Items);
                await using(var grantDb=Context())
                {
                    foreach(var id in new[]{busy,applicant})
                        grantDb.Add(new ResourceGrant(operatorAccount.Id,"cap-01.listCaptainDocuments","captain",id,reviewer.Id,clock.Now));
                    await grantDb.SaveChangesAsync();
                }
                async Task<(DocumentPage Page,string Tag)> Documents(Guid id,string query="")
                {
                    using var response=await Read($"/{id}/documents"+query);
                    response.EnsureSuccessStatusCode();
                    Assert.True(response.Headers.CacheControl?.NoStore);
                    return (wire.Decode<DocumentPage>(await response.Content.ReadAsStringAsync()),response.Headers.ETag!.Tag);
                }
                var refusal=await Documents(applicant);
                var shown=Assert.Single(refusal.Page.Items);
                Assert.Equal((rejected,"id","rejected","unclear"),(shown.Id,shown.Kind,shown.Status,shown.RejectionReason));
                Assert.Null(shown.File);
                // A newer submission supersedes the refusal and moves the evidence revision.
                var submitted=clock.Now;clock.Now=submitted.AddMilliseconds(1);
                await using(var create=Context())
                await using(var tx=await new EfUnitOfWork(create).BeginAsync(FleetTransaction.LockKey,default))
                {
                    await new CaptainReviewStore(create,documents,clock).StageSubmissionAsync(new DocumentReview(replacement,
                        applicant,null,null,"id",Guid.NewGuid(),clock.Now,clock.Now.AddHours(1)),default);
                    await tx.CommitAsync(default);
                }
                var renewed=await Documents(applicant);
                Assert.Equal((replacement,"pending"),(Assert.Single(renewed.Page.Items).Id,renewed.Page.Items[0].Status));
                Assert.NotEqual(refusal.Tag,renewed.Tag);
                clock.Now=submitted;
                var first=await Documents(busy,"?limit=1");
                var rest=await Documents(busy,"?limit=1&cursor="+first.Page.NextCursor);
                Assert.Null(rest.Page.NextCursor);
                Assert.Equal(new[]{"id","vehicle"},first.Page.Items.Concat(rest.Page.Items).Select(d=>d.Kind).Order());
                Assert.All(first.Page.Items.Concat(rest.Page.Items),d=>Assert.Equal("approved",d.Status));
                await Expect(HttpStatusCode.BadRequest,$"/{busy}/documents?cursor="+rejected.ToString("N"));
                await using(var grantDb=Context())
                {
                    foreach(var grant in await grantDb.Set<ResourceGrant>().Where(g=>g.ActorId==operatorAccount.Id&&g.ResourceKind=="captain").ToListAsync())
                        grant.Revoke(reviewer.Id,grant.Version,clock.Now);
                    await grantDb.SaveChangesAsync();
                }
                Assert.Empty((await Captains()).Items);
                await Expect(HttpStatusCode.Forbidden,$"/{busy}/documents");
            }
            var assignmentTamper=await Assert.ThrowsAsync<PostgresException>(()=>verify.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE trips.assignment_presentation SET \"Plate\"='fake' WHERE \"TripId\"={assignment.Id}"));
            Assert.Equal(PostgresErrorCodes.CheckViolation,assignmentTamper.SqlState);
            Assert.Equal(assignment.Id,wire.Decode<Trip>(await accepts[1].Content.ReadAsStringAsync()).Id);
            var routeCount=io.RouteCalls;io.Unavailable=true;
            using(var acceptanceReplay=await RespondOffer(nextOffer.Id,"accept",captainToken,acceptKey))
                acceptanceReplay.EnsureSuccessStatusCode();
            Assert.Equal(routeCount,io.RouteCalls);io.Unavailable=false;
            Assert.Equal(DutyState.Busy,(await new EfFleetDutyStore(verify).ReadAsync(assignment.CaptainId!.Value,default)).Snapshot.State);
            Assert.Equal(DispatchOfferState.Accepted,(await verify.Set<DispatchOffer>().AsNoTracking().SingleAsync(o=>o.Id==nextOffer.Id)).State);
            // An expired/superseded historical offer must not be replayed as a
            // new assignment, even with an otherwise valid request.
            using(var unavailableOffer=await RespondOffer(pending.Id,"accept",captainToken,Guid.NewGuid().ToString("N"),2))
                Assert.Equal(HttpStatusCode.Conflict,unavailableOffer.StatusCode);
            if(reassign)
            {
                var replacementId=Guid.NewGuid();
                var replacementVehicle=new RegisteredVehicle(Guid.NewGuid(),replacementId,a,
                    "Replacement","Verified","NEW","Blue",a.Seats,2022);
                replacementVehicle.Review(1,true,a,true);
                string replacementToken;
                await using(var create=Context())
                {
                    await using var tx=await new EfUnitOfWork(create).BeginAsync(FleetTransaction.LockKey,default);
                    var newAccount=new UserAccount(replacementId,IdentityTestHost.Phone(),"captain",clock.Now);
                    newAccount.UpdateProfile("Verified replacement",null,null);
                    var newDuty=new CaptainDuty(replacementId);
                    newDuty.GoOnline(1,true,replacementVehicle.Eligibility(a,true),clock.Now);
                    create.AddRange(newAccount,replacementVehicle,new FleetDutyRecord(newDuty));
                    await create.SaveChangesAsync();
                    var reviews=new CaptainReviewStore(create,documents,clock);
                    var identityDoc=Guid.NewGuid();var vehicleDoc=Guid.NewGuid();
                    await reviews.StageSubmissionAsync(new DocumentReview(identityDoc,replacementId,null,null,"id",Guid.NewGuid(),clock.Now,clock.Now.AddHours(1)),default);
                    await create.SaveChangesAsync();
                    await reviews.StageDecisionAsync(replacementId,identityDoc,1,true,false,reviewer.Id,Guid.NewGuid(),null,default);
                    await create.SaveChangesAsync();
                    await reviews.StageSubmissionAsync(new DocumentReview(vehicleDoc,replacementId,replacementVehicle.Id,1,"vehicle",Guid.NewGuid(),clock.Now,clock.Now.AddHours(1)),default);
                    await create.SaveChangesAsync();
                    await reviews.StageDecisionAsync(replacementId,vehicleDoc,1,true,false,reviewer.Id,Guid.NewGuid(),null,default);
                    await create.SaveChangesAsync();
                    var approval=(await reviews.CaptainAsync(replacementId,default))!;
                    await reviews.StageCaptainApprovalAsync(replacementId,approval.ReviewVersion,reviewer.Id,Guid.NewGuid(),default);
                    await create.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({TrackingTransaction.LockKey(replacementId)},0))");
                    await new TrackingRepository(create).StoreLatestAsync(replacementId,new(point,clock.Now,5,1),default);
                    await tx.CommitAsync(default);
                }
                await using(var scope=app.Services.CreateAsyncScope())
                {
                    var db=scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
                    replacementToken=scope.ServiceProvider.GetRequiredService<SessionService>()
                        .Create(await db.Set<UserAccount>().SingleAsync(x=>x.Id==replacementId)).AccessToken;
                    await db.SaveChangesAsync();
                }
                async Task<HttpResponseMessage> Reassign(string bearer,Guid target,long version,string key,string reason="captain_unavailable")
                {
                    using var message=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/trips/{assignment.Id}/reassign")
                        {Content=JsonContent.Create(new TripReassignment(target,reason))};
                    message.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                    message.Headers.Add("Idempotency-Key",key);
                    message.Headers.TryAddWithoutValidation("If-Match",$"\"{version}\"");
                    return await client.SendAsync(message);
                }
                async Task<HttpResponseMessage> Candidates(string bearer,string query="")
                {
                    using var message=new HttpRequestMessage(HttpMethod.Get,$"/api/v1/trips/{assignment.Id}/candidates"+query);
                    message.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                    return await client.SendAsync(message);
                }
                // A claim without the exact live trip grant discloses nobody.
                using(var ungranted=await Candidates(operatorToken))Assert.Equal(HttpStatusCode.Forbidden,ungranted.StatusCode);
                var candidateGrant=new ResourceGrant(operatorAccount.Id,"dsp-01.listDispatchCandidates","trip",assignment.Id,reviewer.Id,clock.Now);
                await using(var grantDb=Context()){grantDb.Add(candidateGrant);await grantDb.SaveChangesAsync();}
                foreach(var participant in new[]{token,captainToken})
                    using(var participantDenied=await Candidates(participant))Assert.Equal(HttpStatusCode.Forbidden,participantDenied.StatusCode);
                foreach(var invalid in new[]{"?limit=0","?limit=101","?cursor=bad"})
                    using(var bad=await Candidates(operatorToken,invalid))Assert.Equal(HttpStatusCode.BadRequest,bad.StatusCode);
                using(var listed=await Candidates(operatorToken,"?limit=3"))
                {
                    listed.EnsureSuccessStatusCode();Assert.True(listed.Headers.CacheControl!.NoStore);
                    var candidates=wire.Decode<DispatchCandidatePage>(await listed.Content.ReadAsStringAsync());
                    // The assigned captain and other categories are excluded.
                    var candidate=Assert.Single(candidates.Items);
                    Assert.Equal(replacementId,candidate.CaptainId);Assert.Equal("Verified replacement",candidate.DisplayName);
                    Assert.Equal(45,candidate.PickupEtaSeconds);Assert.Equal(700,candidate.PickupDistanceMeters);
                    Assert.True(candidate.Available);Assert.Null(candidate.Rating);Assert.Null(candidates.NextCursor);
                }
                // The same captain in another city is hours away and is not offered.
                async Task Move(double degrees)
                {
                    await using var moved=Context();
                    Assert.Equal(1,await moved.Database.ExecuteSqlAsync(
                        $"UPDATE geography.captain_locations SET \"Latitude\"=\"Latitude\"+{degrees} WHERE \"CaptainId\"={replacementId}"));
                }
                await Move(-1);
                using(var elsewhere=await Candidates(operatorToken))
                {
                    elsewhere.EnsureSuccessStatusCode();
                    Assert.Empty(wire.Decode<DispatchCandidatePage>(await elsewhere.Content.ReadAsStringAsync()).Items);
                }
                await Move(1);
                using(var exhausted=await Candidates(operatorToken,"?cursor="+replacementId.ToString("N")))
                {
                    exhausted.EnsureSuccessStatusCode();
                    Assert.DoesNotContain(wire.Decode<DispatchCandidatePage>(await exhausted.Content.ReadAsStringAsync()).Items,c=>c.CaptainId==replacementId);
                }
                io.Unavailable=true;
                try{using var providerDown=await Candidates(operatorToken);Assert.Equal(HttpStatusCode.Conflict,providerDown.StatusCode);}
                finally{io.Unavailable=false;}
                var commandKey=Guid.NewGuid().ToString("N");
                using(var reassignDenied=await Reassign(operatorToken,replacementId,assignment.Version,commandKey))
                    Assert.Equal(HttpStatusCode.Forbidden,reassignDenied.StatusCode);
                await using(var grantDb=Context())
                {
                    grantDb.Add(new ResourceGrant(operatorAccount.Id,"dsp-01.reassignTrip","trip",assignment.Id,reviewer.Id,clock.Now));
                    await grantDb.SaveChangesAsync();
                }
                using(var wrongRole=await Reassign(token,replacementId,assignment.Version,commandKey))
                    Assert.Equal(HttpStatusCode.Forbidden,wrongRole.StatusCode);
                using(var stale=await Reassign(operatorToken,replacementId,assignment.Version-1,commandKey))
                    Assert.Equal(HttpStatusCode.PreconditionFailed,stale.StatusCode);
                using(var wrongCategory=await Reassign(operatorToken,approved.Keys.Last(),assignment.Version,commandKey))
                    Assert.Equal(HttpStatusCode.Conflict,wrongCategory.StatusCode);
                using(var wrongReason=await Reassign(operatorToken,replacementId,assignment.Version,commandKey,"unknown"))
                    Assert.Equal(HttpStatusCode.BadRequest,wrongReason.StatusCode);
                io.Unavailable=true;
                try
                {
                    using var providerUnavailable=await Reassign(operatorToken,replacementId,assignment.Version,commandKey);
                    Assert.Equal(HttpStatusCode.Conflict,providerUnavailable.StatusCode);
                }
                finally{io.Unavailable=false;}
                var forbiddenRelease=await Assert.ThrowsAsync<PostgresException>(()=>verify.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE trips.trips SET "Status"='Searching',"CaptainId"=NULL,"OfferId"=NULL,"AssignedAt"=NULL,"Version"="Version"+1
                    WHERE "Id"={assignment.Id}
                    """));
                Assert.Equal(PostgresErrorCodes.CheckViolation,forbiddenRelease.SqlState);
                Assert.Equal(DutyState.Busy,(await new EfFleetDutyStore(verify).ReadAsync(frozen.CaptainId,default)).Snapshot.State);
                Assert.Equal(assignment.Version,(await verify.Set<TripLifecycle>().AsNoTracking().SingleAsync(t=>t.Id==assignment.Id)).Version);
                Assert.Empty(await verify.Set<TripAssignmentRelease>().AsNoTracking().ToListAsync());
                // The replacement reported a new place before being chosen, and again while the offer waits.
                await Duty(d=>d.Heartbeat(d.Snapshot.Version,clock.GetUtcNow()),who:replacementId);
                var replacements=await Task.WhenAll(Reassign(operatorToken,replacementId,assignment.Version,commandKey),
                    Reassign(operatorToken,replacementId,assignment.Version,commandKey));
                try
                {
                    foreach(var response in replacements)
                    {
                        response.EnsureSuccessStatusCode();
                        var released=wire.Decode<Trip>(await response.Content.ReadAsStringAsync());
                        Assert.Equal("searching",released.Status);Assert.Null(released.CaptainId);Assert.Null(released.Vehicle);
                        Assert.Equal(assignment.Version+1,released.Version);
                        Assert.Contains(released.Timeline,e=>e.EventKind=="assignment_released");
                    }
                }
                finally{foreach(var response in replacements)response.Dispose();}
                var history=await verify.Set<TripAssignmentRelease>().AsNoTracking().SingleAsync(r=>r.TripId==assignment.Id);
                Assert.Equal(frozen.OfferId,history.PreviousOfferId);Assert.Equal(replacementId,history.TargetCaptainId);
                // A released trip is no longer eligible for another choice.
                using(var releasedList=await Candidates(operatorToken))Assert.Equal(HttpStatusCode.Conflict,releasedList.StatusCode);
                using(var changedKey=await Reassign(operatorToken,approved.Keys.Last(),assignment.Version,commandKey))
                    Assert.Equal(HttpStatusCode.Conflict,changedKey.StatusCode);
                var alternative=Guid.NewGuid();
                Assert.False(await ReassignmentOfferGuard.AllowsAsync(verify,assignment.Id,history.ReleasedVersion,
                    alternative,history.TargetExpiresAt.AddTicks(-10),default));
                Assert.True(await ReassignmentOfferGuard.AllowsAsync(verify,assignment.Id,history.ReleasedVersion,
                    alternative,history.TargetExpiresAt,default));
                Assert.False(await ReassignmentOfferGuard.AllowsAsync(verify,assignment.Id,history.ReleasedVersion,
                    frozen.CaptainId,history.TargetExpiresAt.AddSeconds(1),default));

                Assert.Null((await new EfFleetDutyStore(verify).ReadAsync(frozen.CaptainId,default)).Snapshot.AssignedTrip);
                Assert.Null((await new EfFleetDutyStore(verify).ReadAsync(replacementId,default)).Snapshot.AssignedTrip);
                using(var oldTracking=await Tracking(assignment.Id,"location",captainToken))
                    Assert.Equal(HttpStatusCode.NotFound,oldTracking.StatusCode);
                using(var oldReplay=await RespondOffer(nextOffer.Id,"accept",captainToken,acceptKey))
                    Assert.Equal(HttpStatusCode.Conflict,oldReplay.StatusCode);
                Assert.Empty((await OwnedTrips(captainToken,"?status=assigned")).Items);
                Assert.Equal(0,(await Sweep(assignment.Id)).Issued);
                await Duty(d=>d.Heartbeat(d.Snapshot.Version,clock.GetUtcNow()),who:replacementId);
                using(var targetOffers=await Offers(replacementToken))
                {
                    targetOffers.EnsureSuccessStatusCode();
                    Assert.Equal(history.TargetOfferId,Assert.Single(wire.Decode<TripOfferPage>(await targetOffers.Content.ReadAsStringAsync()).Items).Id);
                }
                using(var foreignAccept=await RespondOffer(history.TargetOfferId,"accept",captainToken,Guid.NewGuid().ToString("N")))
                    Assert.Equal(HttpStatusCode.NotFound,foreignAccept.StatusCode);
                using(var replaced=await RespondOffer(history.TargetOfferId,"accept",replacementToken,Guid.NewGuid().ToString("N")))
                {
                    replaced.EnsureSuccessStatusCode();
                    var actual=wire.Decode<Trip>(await replaced.Content.ReadAsStringAsync());
                    Assert.Equal(replacementId,actual.CaptainId);Assert.Equal("assigned",actual.Status);
                    Assert.Equal(assignment.Version+2,actual.Version);Assert.Equal("NEW",actual.Vehicle!.Plate);
                    Assert.Equal(2,actual.Timeline.Count(e=>e.Status=="assigned"));
                }
                var snapshots=await verify.Set<TripAssignmentPresentation>().AsNoTracking().Where(p=>p.TripId==assignment.Id).ToListAsync();
                Assert.Equal(2,snapshots.Count);Assert.Equal("Test",snapshots.Single(p=>p.OfferId==frozen.OfferId).Plate);
                Assert.Equal("NEW",snapshots.Single(p=>p.OfferId==history.TargetOfferId).Plate);
                Assert.Equal(2,await verify.Set<DispatchOffer>().CountAsync(o=>o.TripId==assignment.Id&&o.State==DispatchOfferState.Accepted));
                Assert.Equal(assignment.Id,(await new EfFleetDutyStore(verify).ReadAsync(replacementId,default)).Snapshot.AssignedTrip);
                Assert.Null((await new EfFleetDutyStore(verify).ReadAsync(frozen.CaptainId,default)).Snapshot.AssignedTrip);
                Assert.Equal("NEW",Assert.Single((await OwnedTrips(token,"?status=assigned")).Items).Vehicle!.Plate);
                var immutable=await Assert.ThrowsAsync<PostgresException>(()=>verify.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE trips.assignment_releases SET \"ReasonCode\"='fake' WHERE \"PreviousOfferId\"={history.PreviousOfferId}"));
                Assert.Equal(PostgresErrorCodes.CheckViolation,immutable.SqlState);
                using(var obsoleteRelease=await Reassign(operatorToken,replacementId,assignment.Version,commandKey))
                    Assert.Equal(HttpStatusCode.Conflict,obsoleteRelease.StatusCode);

                // Operator cancellation: quoting and executing are separate
                // live grants; the replacement captain is released atomically.
                var cancelVersion=assignment.Version+2;
                async Task<HttpResponseMessage> OperatorCancel(string suffix,object payload,string? key=null)
                {
                    using var message=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/trips/{assignment.Id}/{suffix}"){Content=JsonContent.Create(payload)};
                    message.Headers.Authorization=new AuthenticationHeaderValue("Bearer",operatorToken);
                    if(key is not null)
                    {
                        message.Headers.Add("Idempotency-Key",key);
                        message.Headers.TryAddWithoutValidation("If-Match",$"\"{cancelVersion}\"");
                    }
                    return await client.SendAsync(message);
                }
                async Task Grant(string permission)
                {
                    await using var grantDb=Context();
                    grantDb.Add(new ResourceGrant(operatorAccount.Id,permission,"trip",assignment.Id,reviewer.Id,clock.Now));
                    await grantDb.SaveChangesAsync();
                }
                using(var ungrantedQuote=await OperatorCancel("cancellation-quote",new CancellationRequest("changed")))
                    Assert.Equal(HttpStatusCode.Forbidden,ungrantedQuote.StatusCode);
                await Grant("trp-02.quoteCancellation");
                CancellationQuote operatorQuote;
                using(var quoted=await OperatorCancel("cancellation-quote",new CancellationRequest("changed")))
                {
                    quoted.EnsureSuccessStatusCode();
                    operatorQuote=wire.Decode<CancellationQuote>(await quoted.Content.ReadAsStringAsync());
                    Assert.Equal(cancelVersion,operatorQuote.TripVersion);Assert.Equal(0,operatorQuote.Fee.MinorUnits);
                }
                var operatorAction=new TripAction("cancel","changed",CancellationQuoteId:operatorQuote.Id);
                var operatorCancelKey=Guid.NewGuid().ToString("N");
                using(var ungrantedCancel=await OperatorCancel("actions",operatorAction,operatorCancelKey))
                    Assert.Equal(HttpStatusCode.Forbidden,ungrantedCancel.StatusCode);
                await Grant("trp-01.transitionTrip");
                for(var attempt=0;attempt<2;attempt++)
                    using(var operatorCancelled=await OperatorCancel("actions",operatorAction,operatorCancelKey))
                    {
                        operatorCancelled.EnsureSuccessStatusCode();
                        var final=wire.Decode<Trip>(await operatorCancelled.Content.ReadAsStringAsync());
                        Assert.Equal("cancelled",final.Status);Assert.Equal(cancelVersion+1,final.Version);
                        Assert.Equal("changed",final.CancellationReasonCode);
                    }
                Assert.Null((await new EfFleetDutyStore(verify).ReadAsync(replacementId,default)).Snapshot.AssignedTrip);
                // Both parties learn of each step once, replays included.
                Assert.Equal(["أُلغيت الرحلة","تم العثور على كابتن","تم العثور على كابتن","نبحث عن كابتن آخر"],await Notices(rider.Id,assignment.Id));
                var requests=await verify.Set<DispatchOffer>().CountAsync(o=>o.TripId==assignment.Id&&o.CaptainId==frozen.CaptainId);
                Assert.Equal(Enumerable.Repeat("طلب رحلة جديد",requests).Append("لم تعد الرحلة لديك").ToArray(),await Notices(frozen.CaptainId,assignment.Id));
                Assert.Equal(["أُلغيت الرحلة","طلب رحلة جديد"],await Notices(replacementId,assignment.Id));
                return;
            }
            // Cancel the assigned trip, then book a third category and reject
            // its actual dispatched offer. Rejection is idempotent and does
            // not modify the searching trip.
            cancelPath=$"/api/v1/trips/{assignment.Id}";
            using var assignedQuoteResponse=await CancelRequest("/cancellation-quote",new CancellationRequest("changed"),token);
            assignedQuoteResponse.EnsureSuccessStatusCode();
            var assignedQuote=wire.Decode<CancellationQuote>(await assignedQuoteResponse.Content.ReadAsStringAsync());
            using(var msg=new HttpRequestMessage(HttpMethod.Post,cancelPath+"/actions")
                {Content=JsonContent.Create(new TripAction("cancel","changed",CancellationQuoteId:assignedQuote.Id))})
            {
                msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
                msg.Headers.Add("Idempotency-Key",Guid.NewGuid().ToString("N"));
                msg.Headers.TryAddWithoutValidation("If-Match","\"2\"");
                using var cancelledAssignment=await client.SendAsync(msg);
                cancelledAssignment.EnsureSuccessStatusCode();
            }
            using(var noLocation=await Tracking(assignment.Id,"location",token))
                Assert.Equal(HttpStatusCode.NotFound,noLocation.StatusCode);
            using(var noRoute=await Tracking(assignment.Id,"route",captainToken))
                Assert.Equal(HttpStatusCode.NotFound,noRoute.StatusCode);
            using(var obsoleteReplay=await RespondOffer(nextOffer.Id,"accept",captainToken,acceptKey))
                Assert.Equal(HttpStatusCode.Conflict,obsoleteReplay.StatusCode);
            Trip third;
            using(var thirdBooking=await Book(booking with{QuoteId=result.Quotes.Single(q=>q.CategoryId==b.Id).Id,CouponDiscount=coupon?new(148,"YER"):null},
                Guid.NewGuid().ToString("N"),token))
            {
                thirdBooking.EnsureSuccessStatusCode();
                third=wire.Decode<Trip>(await thirdBooking.Content.ReadAsStringAsync());
            }
            Assert.Equal(1,(await Sweep(third.Id)).Issued);
            var thirdOffer=await verify.Set<DispatchOffer>().AsNoTracking().SingleAsync(o=>o.TripId==third.Id);
            var rejectKey=Guid.NewGuid().ToString("N");
            var reason=new Reason("busy");
            using(var rejected=await RespondOffer(thirdOffer.Id,"reject",otherCaptainToken,rejectKey,reason:reason))
                Assert.Equal(HttpStatusCode.NoContent,rejected.StatusCode);
            using(var rejectionReplay=await RespondOffer(thirdOffer.Id,"reject",otherCaptainToken,rejectKey,reason:reason))
                Assert.Equal(HttpStatusCode.NoContent,rejectionReplay.StatusCode);
            using(var rejectionMismatch=await RespondOffer(thirdOffer.Id,"reject",otherCaptainToken,rejectKey,reason:new("different")))
                Assert.Equal(HttpStatusCode.Conflict,rejectionMismatch.StatusCode);
            Assert.Equal(DispatchOfferState.Rejected,(await verify.Set<DispatchOffer>().AsNoTracking().SingleAsync(o=>o.Id==thirdOffer.Id)).State);
            Assert.Equal(TripLifecycleStatus.Searching,(await verify.Set<TripLifecycle>().AsNoTracking().SingleAsync(t=>t.Id==third.Id)).Status);
            Assert.Equal(0,(await Sweep(third.Id)).Issued);
            Assert.Single(await verify.IdempotencyRecords.AsNoTracking().Where(r=>r.OperationId=="rejectOffer").ToListAsync());
            // Close the searching trip after rejection and exercise the
            // actual arrival and start-code routes on a fourth booking.
            cancelPath=$"/api/v1/trips/{third.Id}";
            using(var quoteThird=await CancelRequest("/cancellation-quote",new CancellationRequest("changed"),token))
            {
                quoteThird.EnsureSuccessStatusCode();
                var cancelThird=wire.Decode<CancellationQuote>(await quoteThird.Content.ReadAsStringAsync());
                using var done=await CancelRequest("/actions",new TripAction("cancel","changed",CancellationQuoteId:cancelThird.Id),
                    token,Guid.NewGuid().ToString("N"));
                done.EnsureSuccessStatusCode();
            }
            Trip fourth;
            using(var fourthBooking=await Book(booking with{QuoteId=recoveredQuote.Id},Guid.NewGuid().ToString("N"),token))
            {
                fourthBooking.EnsureSuccessStatusCode();
                fourth=wire.Decode<Trip>(await fourthBooking.Content.ReadAsStringAsync());
            }
            Assert.Equal(1,(await Sweep(fourth.Id)).Issued);
            var fourthOffer=await verify.Set<DispatchOffer>().AsNoTracking().SingleAsync(o=>o.TripId==fourth.Id);
            using(var accepted=await RespondOffer(fourthOffer.Id,"accept",captainToken,Guid.NewGuid().ToString("N")))
                accepted.EnsureSuccessStatusCode();
            async Task<HttpResponseMessage> Transition(TripAction action,string bearer,long version,string commandKey)
            {
                using var msg=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/trips/{fourth.Id}/actions")
                    {Content=JsonContent.Create(action)};
                msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                msg.Headers.Add("Idempotency-Key",commandKey);
                msg.Headers.TryAddWithoutValidation("If-Match",$"\"{version}\"");
                return await client.SendAsync(msg);
            }
            async Task<HttpResponseMessage> StartCode(string bearer)
            {
                using var msg=new HttpRequestMessage(HttpMethod.Get,$"/api/v1/trips/{fourth.Id}/start-code");
                msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                return await client.SendAsync(msg);
            }
            var arrivalKey=Guid.NewGuid().ToString("N");
            using(var far=await Transition(new("arrive"),captainToken,2,arrivalKey))
                Assert.Equal(HttpStatusCode.Forbidden,far.StatusCode);
            using(var stranger=await Transition(new("arrive"),otherCaptainToken,2,arrivalKey))
                Assert.Equal(HttpStatusCode.NotFound,stranger.StatusCode);
            using(var riderArrive=await Transition(new("arrive"),token,2,arrivalKey))
                Assert.Equal(HttpStatusCode.Forbidden,riderArrive.StatusCode);
            clock.Now=now.AddSeconds(1);
            await using(var gps=Context())
            {
                await using var tx=await new EfUnitOfWork(gps).BeginAsync(FleetTransaction.LockKey,default);
                await gps.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({TrackingTransaction.LockKey(fourthOffer.CaptainId)},0))");
                await new TrackingRepository(gps).StoreLatestAsync(fourthOffer.CaptainId,
                    new(new(io.Pickup.Point.Latitude,io.Pickup.Point.Longitude),clock.GetUtcNow(),5,3),default);
                await tx.CommitAsync(default);
            }
            var arrivals=await Task.WhenAll(Transition(new("arrive"),captainToken,2,arrivalKey),
                Transition(new("arrive"),captainToken,2,arrivalKey));
            Assert.All(arrivals,r=>Assert.Equal(HttpStatusCode.OK,r.StatusCode));
            var arrived=wire.Decode<Trip>(await arrivals[0].Content.ReadAsStringAsync());
            Assert.Equal("arrived",arrived.Status);Assert.Equal(3,arrived.Version);
            Assert.Equal(clock.GetUtcNow(),arrived.ArrivedAt);
            var reportKey=Guid.NewGuid().ToString("N");
            using(var early=await Transition(new("noShow"),captainToken,3,reportKey))
                Assert.Equal(HttpStatusCode.Conflict,early.StatusCode);
            if(reportNoShow)
            {
                clock.Now=arrived.ArrivedAt!.Value.AddSeconds(121);
                using(var stale=await Transition(new("noShow"),captainToken,3,reportKey))
                    Assert.Equal(HttpStatusCode.Conflict,stale.StatusCode);
                async Task Upload(GeoPoint point,long sequence)
                {
                    using var msg=new HttpRequestMessage(HttpMethod.Post,"/api/v1/captains/me/location")
                        {Content=JsonContent.Create(new LocationUpdate(point,clock.Now,5,sequence))};
                    msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",captainToken);
                    using var sent=await client.SendAsync(msg);
                    sent.EnsureSuccessStatusCode();
                }
                await Upload(io.Destination.Point,4);
                using(var farReport=await Transition(new("noShow"),captainToken,3,reportKey))
                    Assert.Equal(HttpStatusCode.Conflict,farReport.StatusCode);
                clock.Now=clock.Now.AddSeconds(1);
                await Upload(io.Pickup.Point,5);
                using(var foreign=await Transition(new("noShow"),otherCaptainToken,3,reportKey))
                    Assert.Equal(HttpStatusCode.NotFound,foreign.StatusCode);
                using(var riderReport=await Transition(new("noShow"),token,3,reportKey))
                    Assert.Equal(HttpStatusCode.Forbidden,riderReport.StatusCode);
                var reports=await Task.WhenAll(Transition(new("noShow"),captainToken,3,reportKey),
                    Transition(new("noShow"),captainToken,3,reportKey));
                try
                {
                    foreach(var response in reports)
                    {
                        response.EnsureSuccessStatusCode();
                        var reported=wire.Decode<Trip>(await response.Content.ReadAsStringAsync());
                        Assert.Equal("noShow",reported.Status);Assert.Equal(4,reported.Version);
                        Assert.Equal("rider_no_show_reported",reported.CancellationReasonCode);
                        Assert.Null(reported.FinalFare);
                    }
                }
                finally{foreach(var response in reports)response.Dispose();}
                using(var changedReport=await Transition(new("complete"),captainToken,3,reportKey))
                    Assert.Equal(HttpStatusCode.Conflict,changedReport.StatusCode);
                using(var duplicate=await Transition(new("noShow"),captainToken,3,Guid.NewGuid().ToString("N")))
                    Assert.Equal(HttpStatusCode.PreconditionFailed,duplicate.StatusCode);
                using(var laterStart=await Transition(new("start",StartCode:"123456"),captainToken,4,Guid.NewGuid().ToString("N")))
                    Assert.Equal(HttpStatusCode.Conflict,laterStart.StatusCode);
                var persisted=await verify.Set<TripLifecycle>().AsNoTracking().SingleAsync(t=>t.Id==fourth.Id);
                Assert.Equal(TripLifecycleStatus.NoShow,persisted.Status);
                Assert.Equal(5,persisted.NoShowSequence);Assert.Equal(120,persisted.NoShowWaitSeconds);
                Assert.Null(persisted.FinalFareMinor);Assert.Null(persisted.CashConfirmedAt);
                var noShowTamper=await Assert.ThrowsAsync<PostgresException>(()=>verify.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE trips.trips SET \"NoShowWaitSeconds\"=121 WHERE \"Id\"={fourth.Id}"));
                Assert.Equal(PostgresErrorCodes.CheckViolation,noShowTamper.SqlState);

                Assert.Null((await new EfFleetDutyStore(verify).ReadAsync(fourthOffer.CaptainId,default)).Snapshot.AssignedTrip);
                var history=await OwnedTrips(token,"?status=noShow");
                Assert.Equal(fourth.Id,Assert.Single(history.Items).Id);
                using(var noTracking=await Tracking(fourth.Id,"location",token))
                    Assert.Equal(HttpStatusCode.NotFound,noTracking.StatusCode);
                Assert.Empty(await verify.Set<Nuqla.Domain.Finance.CaptainEarning>().AsNoTracking().ToListAsync());
                Assert.Equal(["أُغلقت الرحلة","تم العثور على كابتن","وصل الكابتن"],await Notices(rider.Id,fourth.Id));
                return;
            }
            using(var codeDenied=await StartCode(captainToken))Assert.Equal(HttpStatusCode.Forbidden,codeDenied.StatusCode);
            TripStartCode code;
            using(var codeResponse=await StartCode(token))
            {
                codeResponse.EnsureSuccessStatusCode();
                Assert.True(codeResponse.Headers.CacheControl?.NoStore);
                code=wire.Decode<TripStartCode>(await codeResponse.Content.ReadAsStringAsync());
                Assert.Equal(6,code.Code.Length);
            }
            var badCode=code.Code=="000000"?"000001":"000000";
            var wrongKey=Guid.NewGuid().ToString("N");
            var wrongAction=new TripAction("start",StartCode:badCode);
            for(var attempt=0;attempt<2;attempt++)
            {
                using var wrongCode=await Transition(wrongAction,captainToken,3,wrongKey);
                Assert.Equal(HttpStatusCode.Conflict,wrongCode.StatusCode);
                Assert.Equal("start_code_invalid",wire.Decode<Problem>(await wrongCode.Content.ReadAsStringAsync()).Code);
            }
            Assert.Equal(1,(await verify.Set<TripStartChallenge>().AsNoTracking().SingleAsync(c=>c.TripId==fourth.Id)).FailedAttempts);
            using(var changedCode=await Transition(new("start",StartCode:code.Code),captainToken,3,wrongKey))
            {
                Assert.Equal(HttpStatusCode.Conflict,changedCode.StatusCode);
                Assert.Equal("idempotency_conflict",wire.Decode<Problem>(await changedCode.Content.ReadAsStringAsync()).Code);
            }
            using(var reusedAction=await Transition(new("start",StartCode:code.Code),captainToken,3,arrivalKey))
                Assert.Equal(HttpStatusCode.Conflict,reusedAction.StatusCode);
            var startKey=Guid.NewGuid().ToString("N");
            var starts=await Task.WhenAll(Transition(new("start",StartCode:code.Code),captainToken,3,startKey),
                Transition(new("start",StartCode:code.Code),captainToken,3,startKey));
            Assert.All(starts,r=>Assert.Equal(HttpStatusCode.OK,r.StatusCode));
            var started=wire.Decode<Trip>(await starts[0].Content.ReadAsStringAsync());
            Assert.Equal("inProgress",started.Status);Assert.Equal(4,started.Version);
            var challenge=await verify.Set<TripStartChallenge>().AsNoTracking().SingleAsync(c=>c.TripId==fourth.Id);
            Assert.Equal(1,challenge.FailedAttempts);Assert.Equal(started.StartedAt,challenge.ConsumedAt);
            var receipts=await verify.IdempotencyRecords.AsNoTracking().Where(r=>r.Key==startKey||r.Key==wrongKey).ToListAsync();
            Assert.Equal(2,receipts.Count);
            Assert.All(receipts,r=>Assert.DoesNotContain("startCode",r.ResponseJson,StringComparison.OrdinalIgnoreCase));
            var publicHash=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
                System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new {tripId=fourth.Id,version=3L,
                    request=new TripAction("start",StartCode:code.Code)},ContractJson.CreateOptions())));
            Assert.NotEqual(publicHash,receipts.Single(r=>r.Key==startKey).RequestHash);
            var openedMeter=await verify.Set<TripMeter>().AsNoTracking().SingleAsync(m=>m.TripId==fourth.Id);
            Assert.Equal(1,openedMeter.Samples);Assert.Equal(0,openedMeter.DistanceMillimeters);
            Assert.Equal(3,openedMeter.LastSequence);Assert.Equal(4,openedMeter.TripVersion);
            var finishKey=Guid.NewGuid().ToString("N");
            using(var incomplete=await Transition(new("complete"),captainToken,4,finishKey))
                Assert.Equal(HttpStatusCode.Conflict,incomplete.StatusCode);
            var ongoing=await verify.Set<TripLifecycle>().AsNoTracking().SingleAsync(t=>t.Id==fourth.Id);
            Assert.Equal(TripLifecycleStatus.InProgress,ongoing.Status);Assert.Null(ongoing.FinalFareMinor);
            // Stream actual accepted position updates through the canonical
            // coordinated endpoint. No injected completion evidence, quote
            // distance substitution, or client-supplied fare.
            async Task<HttpResponseMessage> Position(LocationUpdate update,string bearer)
            {
                using var msg=new HttpRequestMessage(HttpMethod.Post,"/api/v1/captains/me/location")
                    {Content=JsonContent.Create(update)};
                msg.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                return await client.SendAsync(msg);
            }
            var previousPoint=new GeoCoordinate(io.Pickup.Point.Latitude,io.Pickup.Point.Longitude);
            var startedAt=started.StartedAt!.Value;
            long expectedMillimeters=0;
            LocationUpdate? latest=null;
            for(var step=1;step<=20;step++)
            {
                clock.Now=startedAt.AddSeconds(30*step);
                var fraction=step/20d;
                var position=new GeoCoordinate(io.Pickup.Point.Latitude+
                    (io.Destination.Point.Latitude-io.Pickup.Point.Latitude)*fraction,
                    io.Pickup.Point.Longitude+(io.Destination.Point.Longitude-io.Pickup.Point.Longitude)*fraction);
                expectedMillimeters+=(long)Math.Floor(Math.Max(0,previousPoint.DistanceMetersTo(position)-10)*1000);
                latest=new(new(position.Latitude,position.Longitude),clock.Now,5,3+step);
                if(step==1)
                {
                    using var forbidden=await Position(latest,token);
                    Assert.Equal(HttpStatusCode.Forbidden,forbidden.StatusCode);
                }
                using var update=await Position(latest,captainToken);
                Assert.Equal(HttpStatusCode.NoContent,update.StatusCode);
                previousPoint=position;
            }
            using(var duplicate=await Position(latest!,captainToken))
                Assert.Equal(HttpStatusCode.Conflict,duplicate.StatusCode);
            var measured=await verify.Set<TripMeter>().AsNoTracking().SingleAsync(m=>m.TripId==fourth.Id);
            Assert.Equal(21,measured.Samples);
            Assert.Equal(expectedMillimeters,measured.DistanceMillimeters);
            Assert.False(measured.Invalidated);Assert.Null(measured.SealedAt);
            var completions=await Task.WhenAll(Transition(new("complete"),captainToken,4,finishKey),
                Transition(new("complete"),captainToken,4,finishKey));
            Assert.All(completions,r=>Assert.Equal(HttpStatusCode.OK,r.StatusCode));
            var completed=wire.Decode<Trip>(await completions[0].Content.ReadAsStringAsync());
            Assert.Equal("completed",completed.Status);Assert.Equal(5,completed.Version);
            Assert.Equal(600,completed.ActualDurationSeconds);
            Assert.Equal(expectedMillimeters/1000,completed.ActualDistanceMeters);
            Assert.NotEqual(recoveredQuote.DistanceMeters,completed.ActualDistanceMeters);
            var persistedTariff=await verify.Set<FareTariff>().AsNoTracking().SingleAsync(t=>t.Id==ongoing.TariffId&&t.Version==ongoing.TariffVersion);
            var expectedFare=FareCalculator.Issue(ongoing.RiderId,ongoing.PickupId,ongoing.DestinationId,
                ongoing.ZoneId,ongoing.CategoryId,ongoing.Passengers,expectedMillimeters/1000,600,false,
                persistedTariff,ongoing.BookedAt,TimeSpan.FromMinutes(1));
            Assert.Equal(expectedFare.AmountMinorUnits,completed.FinalFare!.MinorUnits);
            Assert.Equal("pending",completed.PaymentStatus);
            Assert.NotNull((await verify.Set<TripMeter>().AsNoTracking().SingleAsync(m=>m.TripId==fourth.Id)).SealedAt);
            Assert.Equal(DutyState.Online,(await new EfFleetDutyStore(verify).ReadAsync(fourthOffer.CaptainId,default)).Snapshot.State);
            var meterTamper=await Assert.ThrowsAsync<PostgresException>(()=>verify.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE trips.trip_meters SET \"DistanceMillimeters\"=0 WHERE \"TripId\"={fourth.Id}"));
            Assert.Equal(PostgresErrorCodes.CheckViolation,meterTamper.SqlState);
            // Cash confirmation is direct attestation, not a wallet settlement.
            using(var cash=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/trips/{fourth.Id}/cash-confirmation"))
            {
                cash.Headers.Authorization=new AuthenticationHeaderValue("Bearer",captainToken);
                cash.Headers.TryAddWithoutValidation("If-Match","\"5\"");
                cash.Headers.Add("Idempotency-Key",Guid.NewGuid().ToString("N"));
                using var response=await client.SendAsync(cash);
                response.EnsureSuccessStatusCode();
                Assert.Equal(new Money(completed.FinalFare!.MinorUnits-(completed.Discount?.MinorUnits??0),"YER"),wire.Decode<TripCashConfirmation>(await response.Content.ReadAsStringAsync()).Amount);
            }
            using(var read=new HttpRequestMessage(HttpMethod.Get,$"/api/v1/trips/{fourth.Id}"))
            {
                read.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
                using var response=await client.SendAsync(read);
                response.EnsureSuccessStatusCode();
                var paid=wire.Decode<Trip>(await response.Content.ReadAsStringAsync());
                Assert.Equal("succeeded",paid.PaymentStatus);Assert.Equal(6,paid.Version);
            }
            Assert.Empty(await verify.Set<Nuqla.Domain.Wallets.WalletPosting>().AsNoTracking().ToListAsync());
            async Task<HttpResponseMessage> Receipt(string bearer)
            {
                using var request=new HttpRequestMessage(HttpMethod.Get,$"/api/v1/trips/{fourth.Id}/receipt");
                request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                return await client.SendAsync(request);
            }
            using(var foreignReceipt=await Receipt(otherCaptainToken))
                Assert.Equal(HttpStatusCode.NotFound,foreignReceipt.StatusCode);
            using(var receiptResponse=await Receipt(token))
            {
                receiptResponse.EnsureSuccessStatusCode();
                Assert.True(receiptResponse.Headers.CacheControl?.NoStore);
                var receipt=wire.Decode<TripReceipt>(await receiptResponse.Content.ReadAsStringAsync());
                Assert.Equal(completed.FinalFare,receipt.Fare);
                Assert.Equal(completed.FinalFare.MinorUnits-receipt.Discount.MinorUnits,receipt.Paid.MinorUnits);
                Assert.Equal("NU-R-"+fourth.Id.ToString("N"),receipt.ReceiptNumber);
                Assert.Equal(coupon?98:0,receipt.Discount.MinorUnits);
            }
            if(coupon)
            {
                Assert.Equal(new Money(98,"YER"),completed.Discount);
                await Promotions.CouponJourneyChecks.SettleAsync(Context,app.Services,client,clock,token,captainToken,fourth.Id,
                    fourthOffer.CaptainId,expectedFare.AmountMinorUnits,expectedFare.CommissionMinorUnits);
                return;
            }
            async Task<HttpResponseMessage> Rate(Guid id,string bearer,string key,TripRating rating)
            {
                using var request=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/trips/{id}/rating");
                request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                request.Headers.Add("Idempotency-Key",key);
                request.Content=JsonContent.Create(rating);
                return await client.SendAsync(request);
            }
            var ratingKey=Guid.NewGuid().ToString("N");
            var rating=new TripRating(5,"رحلة جيدة");
            using(var foreignRating=await Rate(fourth.Id,otherCaptainToken,Guid.NewGuid().ToString("N"),rating))
                Assert.Equal(HttpStatusCode.NotFound,foreignRating.StatusCode);
            using(var tip=await Rate(fourth.Id,token,Guid.NewGuid().ToString("N"),new TripRating(5,TipBasisPoints:100)))
                Assert.Equal(HttpStatusCode.Conflict,tip.StatusCode);
            using(var cancelledRating=await Rate(assignment.Id,token,Guid.NewGuid().ToString("N"),rating))
                Assert.Equal(HttpStatusCode.Conflict,cancelledRating.StatusCode);
            var ratings=await Task.WhenAll(Rate(fourth.Id,token,ratingKey,rating),Rate(fourth.Id,token,ratingKey,rating));
            try
            {
                Assert.All(ratings,r=>Assert.Equal(HttpStatusCode.OK,r.StatusCode));
                foreach(var rated in ratings)
                    Assert.Equal(new RatingReceipt(fourth.Id,5),wire.Decode<RatingReceipt>(await rated.Content.ReadAsStringAsync()));
            }
            finally{foreach(var response in ratings)response.Dispose();}
            using(var changed=await Rate(fourth.Id,token,ratingKey,new TripRating(4,"رحلة جيدة")))
                Assert.Equal(HttpStatusCode.Conflict,changed.StatusCode);
            using(var duplicate=await Rate(fourth.Id,token,Guid.NewGuid().ToString("N"),rating))
                Assert.Equal(HttpStatusCode.Conflict,duplicate.StatusCode);
            using(var reverseRating=await Rate(fourth.Id,captainToken,Guid.NewGuid().ToString("N"),new TripRating(4)))
                reverseRating.EnsureSuccessStatusCode();
            var savedRatings=await verify.Set<TripParticipantRating>().AsNoTracking().Where(r=>r.TripId==fourth.Id).ToListAsync();
            Assert.Equal(2,savedRatings.Count);
            var received=savedRatings.Single(r=>r.ActorRole=="rider");
            async Task<HttpResponseMessage> Received(string bearer,string query="")
            {
                using var request=new HttpRequestMessage(HttpMethod.Get,"/api/v1/captains/me/ratings"+query);
                request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
                return await client.SendAsync(request);
            }
            using(var own=await Received(captainToken,"?limit=1"))
            {
                own.EnsureSuccessStatusCode();
                var row=Assert.Single(wire.Decode<ReceivedRatingPage>(await own.Content.ReadAsStringAsync()).Items);
                Assert.Equal(received.Id,row.Id);Assert.Equal(fourth.Id,row.TripId);
                Assert.Equal(5,row.Score);Assert.Equal(rating.Comment,row.Comment);
            }
            using(var other=await Received(otherCaptainToken))
            {
                other.EnsureSuccessStatusCode();
                Assert.Empty(wire.Decode<ReceivedRatingPage>(await other.Content.ReadAsStringAsync()).Items);
            }
            using(var foreignRatingCursor=await Received(otherCaptainToken,"?cursor="+received.Id.ToString("N")))
                Assert.Equal(HttpStatusCode.NotFound,foreignRatingCursor.StatusCode);
            using(var riderList=await Received(token))
                Assert.Equal(HttpStatusCode.Forbidden,riderList.StatusCode);
            var ratingTamper=await Assert.ThrowsAsync<PostgresException>(()=>verify.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE trips.participant_ratings SET \"Score\"=1 WHERE \"Id\"={received.Id}"));
            Assert.Equal(PostgresErrorCodes.CheckViolation,ratingTamper.SqlState);
            clock.Now=clock.Now.AddSeconds(1);
            var cashSummary=await new Nuqla.Infrastructure.Finance.CashReconciliationService(verify,clock)
                .ReadAsync(now.AddMinutes(-1),clock.Now,default);
            Assert.True(cashSummary.Balanced);
            Assert.Equal(1,cashSummary.ConfirmedTrips);
            Assert.Equal(expectedFare.AmountMinorUnits,(long)cashSummary.AttestedGrossMinor);
            Assert.Equal(expectedFare.CommissionMinorUnits,(long)cashSummary.RecordedCommissionMinor);
            Assert.Empty(await verify.Set<Nuqla.Domain.Finance.CaptainEarning>().AsNoTracking().ToListAsync());
            await Nuqla.IntegrationTests.Reporting.LiveReportChecks.RunAsync(Context,clock,now,zone.CityId,
                fourth.Id,assignment.Captain!.Id,new(expectedFare.AmountMinorUnits,"YER"),expectedFare.CommissionMinorUnits);
            calls = io.RouteCalls;
            policyCalls = policy.Calls;
            // Both routes share the existing map-work budget, even invalid requests.
            // No further provider work or persistence is permitted by a denied request.
            var rateLimited = false;
            for (var i = 0; i < 61; i++)
            {
                using var invalid = await Post(quotePath, selected, token);
                if (invalid.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    rateLimited = true;
                    break;
                }
                Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            }
            Assert.True(rateLimited);
            using var denied = await Post(optionsPath, request, token);
            Assert.Equal(HttpStatusCode.TooManyRequests, denied.StatusCode);
            Assert.Equal(calls, io.RouteCalls);
            Assert.Equal(policyCalls, policy.Calls);
            Assert.Equal(["انتهت الرحلة","تم العثور على كابتن","وصل الكابتن"],await Notices(rider.Id,fourth.Id));
            // The rider cancelled that trip, so only its captain is told.
            Assert.Equal(["تم العثور على كابتن"],await Notices(rider.Id,assignment.Id));
            Assert.Contains("أُلغيت الرحلة",await Notices(assignment.Captain!.Id,assignment.Id));
        }
        finally
        {
            if (created)
            {
                await using var cleanup = Context();
                await cleanup.Database.EnsureDeletedAsync();
            }
        }
    }

    private sealed class ControlledPolicy : IFareRequestPolicyAuthority
    {
        public int Calls { get; private set; }
        public Task<FareRequestPolicy> ResolveAsync(AuthenticatedActor actor, FareRequest request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new FareRequestPolicy(2, false));
        }
    }

    private sealed class MultiApproval(IReadOnlyDictionary<Guid, Guid> approved) : IFleetApprovalAuthority
    {
        public Task<bool> CaptainApprovedAsync(Guid captainId, CancellationToken ct) =>
            Task.FromResult(approved.ContainsKey(captainId));
        public Task<bool> VehicleDocumentsVerifiedAsync(Guid captainId, Guid vehicleId, long detailsVersion, CancellationToken ct) =>
            Task.FromResult(approved.TryGetValue(captainId, out var vehicle) && vehicle == vehicleId && detailsVersion == 1);
    }

    private static IPricingZoneCommitGuard ZoneGuard(NuqlaDbContext db) =>
        new PricingZoneCommitGuard(db, new ZoneEvidenceGuard(new ZoneRepository(db),
            new PostgresZoneCatalogReadFence(db)));

    private sealed class Approval(Guid captain, Guid vehicle, bool approved) : IFleetApprovalAuthority
    {
        public Task<bool> CaptainApprovedAsync(Guid captainId, CancellationToken ct) =>
            Task.FromResult(approved && captainId == captain);
        public Task<bool> VehicleDocumentsVerifiedAsync(Guid captainId, Guid vehicleId, long detailsVersion, CancellationToken ct) =>
            Task.FromResult(approved && captainId == captain && vehicleId == vehicle && detailsVersion == 1);
    }

    private sealed class ControlledProvider(DateTimeOffset now, GeoCoordinate captain) : ILocationProvider, IRoadRouteProvider, IRoadGeometryProvider
    {
        private int routeCalls, tripRouteCalls;
        public int TripRouteCalls => tripRouteCalls;
        public int RouteCalls => routeCalls;
        public bool Unavailable { get; set; }
        public Address Pickup { get; } = new(Guid.NewGuid(), "pickup", "test pickup", new(-47.3, -125.2));
        public Address Destination { get; } = new(Guid.NewGuid(), "destination", "test destination", new(-47.4, -125.3));
        public Task<Address?> ReverseAsync(GeoPoint point, CancellationToken ct) =>
            Task.FromResult<Address?>(point == Pickup.Point ? Pickup : point == Destination.Point ? Destination : null);
        public Task<AddressPage> SearchAsync(PlaceQuery query, string? cursor, int limit, CancellationToken ct) =>
            Task.FromResult(new AddressPage([]));
        public Task<RouteGeometry> ComputeGeometryAsync(GeoCoordinate origin,GeoCoordinate destination,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if(Unavailable)throw new AppFault(503,"maps_unavailable","خدمة تحديد المسار غير متاحة");
            return Task.FromResult(new RouteGeometry([new(origin.Latitude,origin.Longitude),
                new(destination.Latitude,destination.Longitude)],700,45,now));
        }
        public Task<RoadRouteMetrics> ComputeAsync(GeoCoordinate origin, GeoCoordinate destination, CancellationToken ct)
        {
            Interlocked.Increment(ref routeCalls);
            if (Unavailable) throw new AppFault(503, "maps_unavailable", "خدمة تحديد المسار غير متاحة");
            if (origin != captain) Interlocked.Increment(ref tripRouteCalls);
            return Task.FromResult(origin == captain ? new RoadRouteMetrics(700, 45, now) : new RoadRouteMetrics(1500, 90, now));
        }
    }
}
