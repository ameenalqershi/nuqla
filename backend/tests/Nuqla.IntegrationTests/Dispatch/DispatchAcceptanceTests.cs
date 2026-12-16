using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Dispatch;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Persistence.Configurations;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.IntegrationTests.Dispatch;

public sealed class DispatchAcceptanceTests
{
    [PostgresFact]
    public async Task Actual_participants_commit_single_winner_and_rollback_on_stale_location()
    {
        var source = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(source));
        var cs = new NpgsqlConnectionStringBuilder(source);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_accept_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Open() => new(options.Options);
        var now = new DateTimeOffset(2026, 12, 14, 1, 0, 0, TimeSpan.Zero);
        var clock = new Clock(now.AddSeconds(2));
        var policy = new LocationAcceptancePolicy(TimeSpan.FromMinutes(2), TimeSpan.Zero, 50);
        var presence = TimeSpan.FromMinutes(2);
        var rider = Guid.NewGuid();
        var trip = Guid.NewGuid();
        var category = new FleetCategory(Guid.NewGuid(), "Test", 4, true, null);
        var zone = new ServiceZone(Guid.NewGuid(), Guid.NewGuid(), "Test",
            [new(15,44), new(15,45), new(16,45), new(16,44)], true, 10000);
        var pickup = new GeoCoordinate(15.4, 44.4);
        var point = new GeoCoordinate(15.3, 44.3);
        var tariff = new FareTariff(Guid.NewGuid(), zone.Id, category.Id, 1, 100, 200, 60, 0, 30, 10000, 1250, now, true);
        var quote = FareCalculator.Issue(rider, Guid.NewGuid(), Guid.NewGuid(), zone.Id, category.Id, 4,
            1500, 90, false, tariff, now, TimeSpan.FromMinutes(5));
        quote.BindRouteEvidence(new(zone.Id, 1, 10000, zone.Id, 1, 10000, category.Version,
            pickup.Latitude, pickup.Longitude, 15.5, 44.5, now));
        var presentation=new FareQuotePresentation(quote,new(
            new(quote.PickupId,"Pickup","Verified pickup",pickup.Latitude,pickup.Longitude),
            new(quote.DestinationId,"Destination","Verified destination",15.5,44.5),
            category.Name,45,60));
        quote.MarkConsumed(trip, now.AddSeconds(1));
        var riderActor=new AuthenticatedActor(rider,Guid.NewGuid(),"rider",[]);
        var actors = Enumerable.Range(0, 3).Select(_ =>
            new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "captain", [])).ToArray();
        var vehicles = actors.Select(a => new RegisteredVehicle(Guid.NewGuid(), a.Id, category,
            "Make", "Model", Guid.NewGuid().ToString("N")[..8], "White", 4, 2020)).ToArray();
        var offers = new List<DispatchOffer>();
        await using var setup = Open();
        var created = false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await DatabaseMigrator.MigrateAsync(setup);
            Assert.Empty(await setup.Database.GetPendingMigrationsAsync());
            await using (var tx = await new EfUnitOfWork(setup).BeginAsync(FleetTransaction.LockKey, default))
            {
                setup.AddRange(category, tariff, quote, presentation, TripLifecycle.CreateSearching(trip, rider, InitialCashPolicy.MethodId, quote));
                var riderAccount=new UserAccount(rider,IdentityTestHost.Phone(),"rider",now);
                riderAccount.UpdateProfile("Verified rider",null,null);
                setup.AddRange(riderAccount,new LoginSession(riderActor.SessionId,rider,Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),Guid.NewGuid().ToString("N"),now));
                new ZoneRepository(setup).Add(zone);
                for (var i = 0; i < actors.Length; i++)
                {
                    var actor = actors[i];
                    var vehicle = vehicles[i];
                    vehicle.Review(1, true, category, true);
                    var duty = new CaptainDuty(actor.Id);
                    duty.GoOnline(1, true, vehicle.Eligibility(category, true), now);
                    var captainAccount=new UserAccount(actor.Id,IdentityTestHost.Phone(),"captain",now);
                    captainAccount.UpdateProfile("Verified captain",null,null);
                    setup.AddRange(captainAccount,
                        new LoginSession(actor.SessionId, actor.Id, Guid.NewGuid(),
                            Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"), now),
                        vehicle, new FleetDutyRecord(duty));
                    await setup.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT pg_advisory_xact_lock(hashtextextended({TrackingTransaction.LockKey(actor.Id)}, 0))");
                    await new TrackingRepository(setup).StoreLatestAsync(actor.Id, new(point, now, 5, 1), default);
                }
                await tx.CommitAsync(default);
            }
            var approval = new ApprovedTestVehicles(vehicles);
            var roads = new TestRoads(clock);
            async Task<PickupEstimate> Estimate(int i)
            {
                await using var db = Open();
                return Assert.IsType<PickupEstimate>(await new FleetGeographyService(
                    new TrackingRepository(db), new ZoneRepository(db), roads, policy, clock)
                    .GetPickupEstimateAsync(actors[i].Id, pickup, default));
            }

            // Discover with the actual CAP service and its short transaction,
            // then issue under the trip/fleet/MAP fences; never seed offers directly.
            FleetCandidate[] discovered;
            await using (var discovery = Open())
            {
                var catalog = new EfFleetCatalogStore(discovery);
                var fleet = new FleetDispatchService(catalog, new EfFleetDutyStore(discovery),
                    new CatalogEligibilitySource(catalog, approval), clock);
                var page = await fleet.FindCandidatesWithEvidenceAsync(new EfUnitOfWork(discovery),
                    category.Id, 4, null, 10, presence, default);
                Assert.Null(discovery.Database.CurrentTransaction);
                discovered = actors.Select(a => Assert.Single(page.Candidates, c => c.CaptainId == a.Id)).ToArray();
            }
            var estimates = new[] { await Estimate(0), await Estimate(1), await Estimate(2) };
            async Task<DispatchOffer> Issue(FleetCandidate candidate, PickupEstimate estimate, bool commit)
            {
                await using var db = Open();
                var catalog = new EfFleetCatalogStore(db);
                var fleet = new FleetDispatchService(catalog, new EfFleetDutyStore(db),
                    new CatalogEligibilitySource(catalog, approval), clock);
                var participant = new DispatchOfferIssuanceParticipant(new EfDispatchOfferStore(db),
                    new TripDispatchParticipant(db, clock), fleet,
                    new PickupLocationCommitGuard(new PostgresPickupLocationReadFence(db),
                        new PostgresZoneCatalogReadFence(db), new ZoneRepository(db), policy, clock),
                    new PostgresDispatchAcceptanceFence(db, clock), clock);
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(trip), default);
                var offer = await participant.StageIssueAsync(trip, 1, candidate, estimate, null,
                    new DispatchIssuancePolicy(TimeSpan.FromMinutes(1), presence, 10), default);
                if (commit) await tx.CommitAsync(default);
                return offer;
            }
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                Issue(discovered[0] with { DutyVersion = discovered[0].DutyVersion + 1 }, estimates[0], true))).Status);
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                Issue(discovered[0], estimates[0] with { DurationSeconds = 1 }, true))).Status);
            await Issue(discovered[0], estimates[0], false);
            await using (var check = Open())
                Assert.False(await check.Set<DispatchOffer>().AnyAsync());
            offers.Add(await Issue(discovered[0], estimates[0], true));
            offers.Add(await Issue(discovered[1], estimates[1], true));
            offers.Add(await Issue(discovered[2], estimates[2], true));
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                Issue(discovered[0], estimates[0], true))).Status);
            Assert.All(offers, o =>
            {
                Assert.Equal(category.Version, o.CategoryVersion);
                Assert.Equal(clock.GetUtcNow().AddMinutes(1), o.ExpiresAt);
                Assert.Equal(DispatchOfferState.Pending, o.State);
            });

            async Task<DispatchAcceptance> Accept(int i, PickupEstimate estimate, bool commit)
            {
                await using var db = Open();
                var catalog = new EfFleetCatalogStore(db);
                var fleet = new FleetDispatchService(catalog, new EfFleetDutyStore(db),
                    new CatalogEligibilitySource(catalog, approval), clock);
                var participant = new DispatchAcceptanceParticipant(new EfDispatchOfferStore(db),
                    new TripDispatchParticipant(db, clock), fleet,
                    new PickupLocationCommitGuard(new PostgresPickupLocationReadFence(db),
                        new PostgresZoneCatalogReadFence(db), new ZoneRepository(db), policy, clock),
                    new PostgresDispatchAcceptanceFence(db, clock), clock);
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(trip), default);
                var result = await participant.StageAcceptAsync(actors[i], trip, offers[i].Id, 1,
                    estimate, presence, default);
                if (commit) await tx.CommitAsync(default);
                return result;
            }

            // Alter only the observed route metric; the original MAP proof must
            // reject it after CAP has staged duty, and the transaction rolls back.
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                Accept(0, estimates[0] with { DurationSeconds = 1 }, true))).Status);
            // A successful stage without commit must also leave everything unchanged.
            await Accept(0, estimates[0], false);
            await using (var check = Open())
            {
                Assert.All(await check.Set<DispatchOffer>().AsNoTracking().ToListAsync(),
                    x => Assert.Equal(DispatchOfferState.Pending, x.State));
                Assert.Equal(TripLifecycleStatus.Searching, (await check.Set<TripLifecycle>().SingleAsync()).Status);
                foreach (var actor in actors)
                    Assert.Equal(DutyState.Online, (await new EfFleetDutyStore(check).ReadAsync(actor.Id, default)).Snapshot.State);
            }
            var keys = actors.Select(_ => Guid.NewGuid().ToString("N")).ToArray();
            async Task<DispatchAcceptance> Command(int i, PickupEstimate? estimate, long version = 1)
            {
                await using var db = Open();
                var catalog = new EfFleetCatalogStore(db);
                var fleet = new FleetDispatchService(catalog, new EfFleetDutyStore(db),
                    new CatalogEligibilitySource(catalog, approval), clock);
                var store = new EfDispatchOfferStore(db);
                var participant = new DispatchAcceptanceParticipant(store,
                    new TripDispatchParticipant(db, clock), fleet,
                    new PickupLocationCommitGuard(new PostgresPickupLocationReadFence(db),
                        new PostgresZoneCatalogReadFence(db), new ZoneRepository(db), policy, clock),
                    new PostgresDispatchAcceptanceFence(db, clock), clock);
                var command = new DispatchAcceptanceCommand(store, new EfDispatchCommandSession(db, clock),
                    new IdempotentCommand(db, new EfUnitOfWork(db), clock), participant);
                return await command.ExecuteAsync(actors[i], offers[i].Id, version, keys[i],
                    estimate, presence, default);
            }

            // Simulate a historical booking revision that differs from the
            // current category/offer, without changing the live fleet catalog.
            // Use a test-only persisted fixture mutation under the trip lock.
            async Task SetBookedCategoryRevision(long revision)
            {
                await using var db = Open();
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(trip), default);
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE trips.trips SET \"CategoryVersion\" = {revision} WHERE \"Id\" = {trip}");
                await tx.CommitAsync(default);
            }
            await SetBookedCategoryRevision(category.Version + 1);
            var staleCategory = await Assert.ThrowsAsync<AppFault>(() => Command(0, estimates[0]));
            Assert.Equal(412, staleCategory.Status);
            Assert.Equal("version_conflict", staleCategory.Code);
            await using (var check = Open())
            {
                Assert.Equal(TripLifecycleStatus.Searching, (await check.Set<TripLifecycle>().SingleAsync()).Status);
                Assert.Equal(category.Version + 1, (await check.Set<TripLifecycle>().SingleAsync()).CategoryVersion);
                Assert.All(await check.Set<DispatchOffer>().AsNoTracking().ToListAsync(),
                    x => Assert.Equal(DispatchOfferState.Pending, x.State));
                Assert.Equal(DutyState.Online, (await new EfFleetDutyStore(check)
                    .ReadAsync(actors[0].Id, default)).Snapshot.State);
                Assert.False(await check.IdempotencyRecords.AnyAsync(x =>
                    x.OperationId == DispatchAcceptanceCommand.Operation));
            }
            // Restore the original fixture; the same key is still usable.
            await SetBookedCategoryRevision(category.Version);

            // Failure does not store a replay; the same key can recover.
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Command(0, null))).Status);
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                Command(0, estimates[0] with { DurationSeconds = 1 }))).Status);
            await using (var check = Open())
                Assert.False(await check.IdempotencyRecords.AnyAsync(x =>
                    x.OperationId == DispatchAcceptanceCommand.Operation));
            async Task Reject(AuthenticatedActor actor, long version, bool commit)
            {
                await using var db = Open();
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(trip), default);
                var participant = new DispatchRejectionParticipant(new EfDispatchOfferStore(db),
                    new PostgresDispatchAcceptanceFence(db, clock), clock);
                await participant.StageRejectAsync(actor, trip, offers[2].Id, version, default);
                if (commit) await tx.CommitAsync(default);
            }
            Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() => Reject(actors[0], 1, true))).Status);
            Assert.Equal(412, (await Assert.ThrowsAsync<AppFault>(() => Reject(actors[2], 2, true))).Status);
            await Reject(actors[2], 1, false);
            await using (var check = Open())
                Assert.Equal(DispatchOfferState.Pending, (await check.Set<DispatchOffer>().SingleAsync(x => x.Id == offers[2].Id)).State);
            await Reject(actors[2], 1, true);
            Assert.Equal(412, (await Assert.ThrowsAsync<AppFault>(() => Reject(actors[2], 1, true))).Status);
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Reject(actors[2], 2, true))).Status);
            Assert.Equal(412, (await Assert.ThrowsAsync<AppFault>(() => Command(2, estimates[2], 1))).Status);
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Command(2, estimates[2], 2))).Status);
            await using (var check = Open())
            {
                var rejected = await check.Set<DispatchOffer>().SingleAsync(x => x.Id == offers[2].Id);
                Assert.Equal(DispatchOfferState.Rejected, rejected.State);
                Assert.Equal(2L, rejected.Version);
                Assert.Null(rejected.AssignedTripVersion);
                Assert.Equal(TripLifecycleStatus.Searching, (await check.Set<TripLifecycle>().SingleAsync()).Status);
                Assert.Equal(DutyState.Online, (await new EfFleetDutyStore(check).ReadAsync(actors[2].Id, default)).Snapshot.State);
            }
            async Task<DispatchAcceptance?> TryAccept(int i)
            {
                try { return await Command(i, estimates[i]); }
                catch (AppFault e) when (e.Status is 409 or 412) { return null; }
            }
            var winner = Assert.Single((await Task.WhenAll(TryAccept(0), TryAccept(1))).OfType<DispatchAcceptance>());
            await using var verify = Open();
            var assigned = await verify.Set<TripLifecycle>().AsNoTracking().SingleAsync();
            Assert.Equal(TripLifecycleStatus.Assigned, assigned.Status);
            Assert.Equal(winner.CaptainId, assigned.CaptainId);
            Assert.Equal(winner.OfferId, assigned.OfferId);
            Assert.Equal(winner.TripVersion, assigned.Version);
            var rows = await verify.Set<DispatchOffer>().AsNoTracking().ToListAsync();
            Assert.Equal(winner.OfferId, Assert.Single(rows, x => x.State == DispatchOfferState.Accepted).Id);
            Assert.Single(rows, x => x.State == DispatchOfferState.Superseded);
            Assert.Equal(offers[2].Id, Assert.Single(rows, x => x.State == DispatchOfferState.Rejected).Id);
            foreach (var actor in actors)
            {
                var duty = (await new EfFleetDutyStore(verify).ReadAsync(actor.Id, default)).Snapshot;
                Assert.Equal(actor.Id == winner.CaptainId ? DutyState.Busy : DutyState.Online, duty.State);
            }
            Assert.Equal(trip, (await verify.Set<FareQuote>().AsNoTracking().SingleAsync()).ConsumedBookingId);
            var winnerIndex = Array.FindIndex(actors, a => a.Id == winner.CaptainId);
            Assert.True(winnerIndex >= 0);
            // Same-key replay is independent of MAP availability, and a changed
            // If-Match equivalent is a mismatch, not a second assignment.
            var replays = await Task.WhenAll(Command(winnerIndex, null), Command(winnerIndex, null));
            Assert.All(replays, r => Assert.Equal(winner, r));
            Assert.Equal("idempotency_conflict", (await Assert.ThrowsAsync<AppFault>(() =>
                Command(winnerIndex, null, 2))).Code);
            Assert.Single(await verify.IdempotencyRecords.AsNoTracking()
                .Where(x => x.OperationId == DispatchAcceptanceCommand.Operation).ToListAsync());
            await using (var revoke = Open())
            {
                var session = await revoke.Set<LoginSession>().SingleAsync(x => x.Id == actors[winnerIndex].SessionId);
                session.Revoke(clock.GetUtcNow());
                await revoke.SaveChangesAsync();
            }
            Assert.Equal(401, (await Assert.ThrowsAsync<AppFault>(() => Command(winnerIndex, null))).Status);
            Assert.Equal(3, roads.Calls); // no provider calls under acceptance locks

            // A pre-start cancellation must release the actual winner's busy
            // assignment without reopening accepted/rejected offers.
            var cancelPolicy=new PreStartCancellationPolicy(Guid.NewGuid(),1,TimeSpan.FromMinutes(1),presence,["changed"]);
            TripCancellationService Cancellation(NuqlaDbContext db)
            {
                var catalog=new EfFleetCatalogStore(db);
                var fleet=new FleetDispatchService(catalog,new EfFleetDutyStore(db),
                    new CatalogEligibilitySource(catalog,approval),clock);
                return new(db,clock,cancelPolicy,new PostgresDispatchAcceptanceFence(db,clock),fleet);
            }
            Nuqla.Contracts.V1.CancellationQuote cancelQuote;
            await using(var db=Open())
                cancelQuote=await Cancellation(db).QuoteAsync(riderActor,trip,new("changed"),default);
            Assert.Equal(assigned.Version,cancelQuote.TripVersion);
            Assert.Equal(0,cancelQuote.Fee.MinorUnits);
            var cancelKey=Guid.NewGuid().ToString("N");
            async Task<Nuqla.Contracts.V1.Trip> Cancel(long version,string key,Guid quoteId)
            {
                await using var db=Open();
                return await Cancellation(db).CancelAsync(riderActor,trip,version,key,new("cancel","changed",CancellationQuoteId:quoteId),default);
            }
            Assert.Equal(412,(await Assert.ThrowsAsync<AppFault>(()=>Cancel(1,cancelKey,cancelQuote.Id))).Status);
            Assert.Equal("cancellation_quote_expired",(await Assert.ThrowsAsync<AppFault>(()=>Cancel(assigned.Version,cancelKey,Guid.NewGuid()))).Code);
            var cancelled=await Task.WhenAll(Cancel(assigned.Version,cancelKey,cancelQuote.Id),Cancel(assigned.Version,cancelKey,cancelQuote.Id));
            Assert.All(cancelled,x=>
            {
                Assert.Equal("cancelled",x.Status);
                Assert.Equal("changed",x.CancellationReasonCode);
                Assert.Equal(assigned.Version+1,x.Version);
                Assert.Equal(winner.CaptainId,x.CaptainId);
            });
            verify.ChangeTracker.Clear();
            var terminal=await verify.Set<TripLifecycle>().AsNoTracking().SingleAsync();
            Assert.Equal(TripLifecycleStatus.Cancelled,terminal.Status);
            Assert.Equal(cancelQuote.Id,terminal.CancellationQuoteId);
            Assert.Equal(DutyState.Online,(await new EfFleetDutyStore(verify).ReadAsync(winner.CaptainId,default)).Snapshot.State);
            Assert.Equal(rows.Select(x=>x.State).Order(),(await verify.Set<DispatchOffer>().AsNoTracking().ToListAsync()).Select(x=>x.State).Order());
            Assert.Single(await verify.IdempotencyRecords.Where(x=>x.OperationId=="trip.cancel.internal.v1").ToListAsync());
            Assert.Equal(trip,(await verify.Set<FareQuote>().AsNoTracking().SingleAsync()).ConsumedBookingId);

        }
        finally { if (created) await setup.Database.EnsureDeletedAsync(); }
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
    private sealed class ApprovedTestVehicles(RegisteredVehicle[] vehicles) : IFleetApprovalAuthority
    {
        public Task<bool> CaptainApprovedAsync(Guid captainId, CancellationToken ct) =>
            Task.FromResult(vehicles.Any(v => v.CaptainId == captainId));
        public Task<bool> VehicleDocumentsVerifiedAsync(Guid captainId, Guid vehicleId, long detailsVersion, CancellationToken ct) =>
            Task.FromResult(vehicles.Any(v => v.CaptainId == captainId && v.Id == vehicleId && detailsVersion == 1));
    }
    private sealed class TestRoads(Clock clock) : IRoadRouteProvider
    {
        public int Calls { get; private set; }
        public Task<RoadRouteMetrics> ComputeAsync(GeoCoordinate origin, GeoCoordinate destination, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new RoadRouteMetrics(700, 45, clock.GetUtcNow()));
        }
    }
}
