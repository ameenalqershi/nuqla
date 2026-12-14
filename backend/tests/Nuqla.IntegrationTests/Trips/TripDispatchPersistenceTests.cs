using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Pricing;
using Nuqla.Infrastructure.Promotions;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Persistence.Configurations;
using Nuqla.Infrastructure.Trips;
using Npgsql;

namespace Nuqla.IntegrationTests.Trips;

public sealed class TripDispatchPersistenceTests
{
    private static readonly DateTimeOffset Now = new(2026,12,14,1,0,0,TimeSpan.Zero);
    public sealed class TripTestModel(ModelCustomizerDependencies dependencies) : RelationalModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder,context);
            TripConfiguration.Apply(modelBuilder);
        }
    }

    private static DbContextOptions<NuqlaDbContext> Options(string cs)
    {
        var builder = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(builder,cs);
        builder.ReplaceService<IModelCustomizer,TripTestModel>();
        return builder.Options;
    }

    [Fact]
    public void Opt_in_model_has_concurrency_and_unique_quote_offer_and_active_captain()
    {
        using var db = new NuqlaDbContext(Options("Host=localhost;Database=nuqla_model_test;Username=unused"));
        var entity = db.Model.FindEntityType(typeof(TripLifecycle))!;
        Assert.True(entity.FindProperty(nameof(TripLifecycle.Version))!.IsConcurrencyToken);
        foreach (var property in new[] { nameof(TripLifecycle.QuoteId), nameof(TripLifecycle.OfferId), nameof(TripLifecycle.CaptainId) })
            Assert.Contains(entity.GetIndexes(), i => i.IsUnique && i.Properties.Count == 1 && i.Properties[0].Name == property);
    }

    [PostgresFact]
    public async Task Persisted_trip_requires_exact_lock_and_rejects_competing_assignment_with_rollback()
    {
        var source = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(source));
        var cs = new NpgsqlConnectionStringBuilder(source);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_trp_" + Guid.NewGuid().ToString("N") + "_test";
        var options = Options(cs.ConnectionString);
        NuqlaDbContext Open() => new(options);
        var rider = Guid.NewGuid();
        var captain = Guid.NewGuid();
        var other = Guid.NewGuid();
        var tripId = Guid.NewGuid();
        var offer = Guid.NewGuid();
        var clock = new FixedClock();
        var payment = Guid.NewGuid();
        TripBookingParticipant Booking(NuqlaDbContext db)
        {
            var repo = new PricingRepository(db);
            var bindings = new CouponQuoteBindingStore(db);
            var coupons = new PersistedCouponBookingParticipant(new CouponBookingService(
                new PromotionRepository(db,new UnusedTripFacts(),new CouponQuoteFactsAdapter(new CouponFareFactsReader(repo,clock))),
                clock,DiscountRounding.NearestTiesUp),bindings);
            var catalog = new EfFleetCatalogStore(db);
            var fleet = new FleetDispatchService(catalog,new EfFleetDutyStore(db),new UnusedEligibility(),clock);
            var pricing = new PricingService(repo,new EfUnitOfWork(db),clock,
                new PromotionBookingCouponGuard(bindings,coupons),
                new PricingZoneCommitGuard(db,new ZoneEvidenceGuard(new ZoneRepository(db),new PostgresZoneCatalogReadFence(db))),
                new PricingFleetCommitGuard(db,fleet));
            return new(db,pricing,new ControlledPayment(payment),clock);
        }
        var riderActor = new AuthenticatedActor(rider,Guid.NewGuid(),"rider",[]);
        var captainActor = new AuthenticatedActor(captain,Guid.NewGuid(),"captain",[]);
        var otherActor = new AuthenticatedActor(other,Guid.NewGuid(),"captain",[]);
        await using var setup = Open();
        var created = false;
        try
        {
            // New module mapping only: not a claim of serial migration acceptance.
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await setup.Database.EnsureCreatedAsync();
            setup.AddRange(new UserAccount(rider,IdentityTestHost.Phone(),"rider",Now),
                new UserAccount(captain,IdentityTestHost.Phone(),"captain",Now),
                new UserAccount(other,IdentityTestHost.Phone(),"captain",Now));
            foreach (var actor in new[] { riderActor,captainActor,otherActor })
                setup.Add(new LoginSession(actor.SessionId,actor.Id,Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),Guid.NewGuid().ToString("N"),Now));
            var zone = Guid.NewGuid();
            var category = Guid.NewGuid();
            var tariff = new FareTariff(Guid.NewGuid(),zone,category,1,100,200,60,0,30,10000,1250,Now,true);
            var quote = FareCalculator.Issue(rider,Guid.NewGuid(),Guid.NewGuid(),zone,category,4,1500,90,
                false,tariff,Now,TimeSpan.FromMinutes(5));
            quote.BindRouteEvidence(new(zone,1,10000,zone,1,10000,1,15.35,44.2,15.4,44.3,Now));
            setup.AddRange(tariff,quote,new FleetCategory(category,"Test",4,true,null));
            await using (var seed = await new EfUnitOfWork(setup).BeginAsync(ZoneCatalogTransaction.LockKey,default))
            {
                new ZoneRepository(setup).Add(new ServiceZone(zone,Guid.NewGuid(),"Test",
                    [new(15.1,44.1),new(15.1,44.6),new(15.6,44.6),new(15.6,44.1)],true,10000));
                await seed.CommitAsync(default);
            }
            var context = new ResolvedFareContext(quote.PickupId,quote.DestinationId,zone,category,4,
                1500,90,false,quote.RouteEvidence);
            Task<TripLifecycle> Stage(NuqlaDbContext db,Guid method) =>
                Booking(db).StagePlainBookingAsync(riderActor,tripId,quote.Id,method,context,TimeSpan.FromMinutes(1),default);
            await using (var db = Open())
                await Assert.ThrowsAsync<InvalidOperationException>(() => Stage(db,payment));
            await using (var db = Open())
            {
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TripBookingTransaction.LockKey(rider),default);
                var denied = await Assert.ThrowsAsync<AppFault>(()=>Stage(db,Guid.NewGuid()));
                Assert.Equal(403,denied.Status);
            }
            await using (var db = Open())
            {
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TripBookingTransaction.LockKey(rider),default);
                var staged = await Stage(db,payment);
                Assert.Equal(quote.Id,staged.QuoteId);
                Assert.Equal(quote.Seats,staged.Passengers);
                Assert.Equal(quote.AmountMinorUnits,staged.QuotedFareMinor);
                await db.SaveChangesAsync();
                // Roll back quote consumption and trip together.
            }
            await using (var db = Open())
            {
                Assert.Null((await db.Set<FareQuote>().AsNoTracking().SingleAsync(q=>q.Id==quote.Id)).ConsumedBookingId);
                Assert.False(await db.Set<TripLifecycle>().AnyAsync(x=>x.Id==tripId));
            }
            async Task<int> Book()
            {
                await using var db = Open();
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TripBookingTransaction.LockKey(rider),default);
                try
                {
                    await Stage(db,payment);
                    await tx.CommitAsync(default);
                    return 200;
                }
                catch (AppFault fault) { return fault.Status; }
            }
            var bookings = await Task.WhenAll(Book(),Book());
            Assert.Single(bookings,x=>x==200);
            Assert.Single(bookings,x=>x==409);
            await using (var db = Open())
                Assert.Equal(tripId,(await db.Set<FareQuote>().AsNoTracking().SingleAsync(q=>q.Id==quote.Id)).ConsumedBookingId);

            await using (var db = Open())
            {
                var p = new TripDispatchParticipant(db,clock);
                var facts = Assert.IsType<DispatchableTripFacts>(await p.ReadDispatchableAsync(tripId,default));
                Assert.Equal(rider,facts.RiderId);
                Assert.Equal(category,facts.CategoryId);
                Assert.Equal(quote.RouteEvidence!.CategoryVersion,facts.CategoryVersion);
                Assert.Equal(4,facts.Passengers);
                Assert.Equal(15.35,facts.CanonicalPickup.Latitude);
                Assert.Equal(1,facts.Version);
                var riderFacts = Assert.IsType<TripParticipantFacts>(await p.ReadAsync(riderActor,tripId,default));
                Assert.Equal(TripLifecycleStatus.Searching,riderFacts.Status);
                Assert.Null(await p.ReadAsync(captainActor,tripId,default));
                Assert.Null(await p.ReadAsync(riderActor with { SessionId = captainActor.SessionId },tripId,default));
                Assert.Null(await p.ReadAsync(riderActor with { Role = "control" },tripId,default));
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    p.ReadUnderTripLockAsync(riderActor,tripId,default));
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    p.StageAssignmentAsync(tripId,1,captain,offer,Now.AddSeconds(3),default));
                await using var wrong = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(Guid.NewGuid()),default);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    p.StageAssignmentAsync(tripId,1,captain,offer,Now.AddSeconds(3),default));
            }
            await using (var db = Open())
            {
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId),default);
                var p = new TripDispatchParticipant(db,clock);
                Assert.Equal(2,await p.StageAssignmentAsync(tripId,1,captain,offer,Now.AddSeconds(3),default));
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    p.ReadUnderTripLockAsync(captainActor,tripId,default));
                await db.SaveChangesAsync();
                Assert.Equal(captain,(await p.ReadUnderTripLockAsync(captainActor,tripId,default))!.CaptainId);
                // Dispose without commit: staged assignment must not survive.
            }
            await using (var db = Open())
                Assert.NotNull(await new TripDispatchParticipant(db,clock).ReadDispatchableAsync(tripId,default));

            async Task<int> Assign(Guid actor, Guid offerId)
            {
                await using var db = Open();
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId),default);
                try
                {
                    await new TripDispatchParticipant(db,clock).StageAssignmentAsync(tripId,1,actor,offerId,Now.AddSeconds(3),default);
                    await tx.CommitAsync(default);
                    return 200;
                }
                catch (AppFault fault) { return fault.Status; }
            }
            var results = await Task.WhenAll(Assign(captain,offer),Assign(other,Guid.NewGuid()));
            Assert.Single(results,x => x == 200);
            Assert.Single(results,x => x == 412);
            await using (var verify = Open())
            {
                var trip = await verify.Set<TripLifecycle>().AsNoTracking().SingleAsync(x => x.Id == tripId);
                Assert.Equal(2,trip.Version);
                Assert.Equal(TripLifecycleStatus.Assigned,trip.Status);
                Assert.Contains(trip.CaptainId!.Value,new[] { captain,other });
                Assert.NotNull(trip.OfferId);
                var participant = new TripDispatchParticipant(verify,clock);
                Assert.Null(await participant.ReadDispatchableAsync(tripId,default));
                var assigned = trip.CaptainId == captain ? captainActor : otherActor;
                var notAssigned = trip.CaptainId == captain ? otherActor : captainActor;
                Assert.NotNull(await participant.ReadAsync(assigned,tripId,default));
                Assert.Null(await participant.ReadAsync(notAssigned,tripId,default));
                // A trip row alone is not proof of current fleet assignment.
                async Task<int> Arrive(AuthenticatedActor actor, long version, bool approved, bool commit)
                {
                    await using var db = Open();
                    await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId),default);
                    try
                    {
                        var result = await new TripDispatchParticipant(db,clock).StageArrivedAsync(actor,tripId,version,
                            new ControlledArrival(tripId,assigned.Id,approved),default);
                        Assert.Equal(TripLifecycleStatus.Arrived,result.Status);
                        Assert.Equal(3,result.Version);
                        await db.SaveChangesAsync();
                        if (commit) await tx.CommitAsync(default);
                        return 200;
                    }
                    catch (AppFault fault) { return fault.Status; }
                }
                Assert.Equal(409,await Arrive(assigned,2,true,true));
                // Isolated fixture for CAP's persisted assignment, not a DSP qualification.
                await using (var db = Open())
                {
                    await using var tx = await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,default);
                    db.Add(new FleetDutyRecord(CaptainDuty.Restore(assigned.Id,
                        new DutySnapshot(DutyState.Busy,2,Now.AddSeconds(3),null,null,null,tripId,Guid.NewGuid()))));
                    await tx.CommitAsync(default);
                }
                Assert.Equal(404,await Arrive(notAssigned,2,true,true));
                Assert.Equal(412,await Arrive(assigned,1,true,true));
                Assert.Equal(403,await Arrive(assigned,2,false,true));
                Assert.Equal(200,await Arrive(assigned,2,true,false));
                Assert.Equal(TripLifecycleStatus.Assigned,(await participant.ReadAsync(assigned,tripId,default))!.Status);
                var arrivalKey = Guid.NewGuid().ToString("N");
                async Task<TripArrivalReceipt> ArriveCommand(AuthenticatedActor actor, long version,
                    string key, bool approved)
                {
                    await using var db = Open();
                    var p = new TripDispatchParticipant(db,clock);
                    var command = new TripArrivalCommand(p,p,new IdempotentCommand(db,new EfUnitOfWork(db),clock));
                    return await command.ExecuteAsync(actor,tripId,version,key,
                        new ControlledArrival(tripId,assigned.Id,approved),default);
                }
                var denied = await Assert.ThrowsAsync<AppFault>(()=>ArriveCommand(assigned,2,arrivalKey,false));
                Assert.Equal(403,denied.Status);
                Assert.False(await verify.IdempotencyRecords.AsNoTracking().AnyAsync(x=>
                    x.ActorId==assigned.Id && x.OperationId==TripArrivalCommand.Operation && x.Key==arrivalKey));
                var arrivals = await Task.WhenAll(ArriveCommand(assigned,2,arrivalKey,true),
                    ArriveCommand(assigned,2,arrivalKey,true));
                Assert.Equal(arrivals[0],arrivals[1]);
                Assert.Equal(3,arrivals[0].Version);
                // Replay bypasses the authority, not the current participant check.
                Assert.Equal(arrivals[0],await ArriveCommand(assigned,2,arrivalKey,false));
                var changed = await Assert.ThrowsAsync<AppFault>(()=>ArriveCommand(assigned,3,arrivalKey,true));
                Assert.Equal("idempotency_conflict",changed.Code);
                var duplicate = await Assert.ThrowsAsync<AppFault>(()=>
                    ArriveCommand(assigned,2,Guid.NewGuid().ToString("N"),true));
                Assert.Equal(412,duplicate.Status);
                Assert.Equal(1,await verify.IdempotencyRecords.AsNoTracking().CountAsync(x=>
                    x.ActorId==assigned.Id && x.OperationId==TripArrivalCommand.Operation));
                Assert.Equal(TripLifecycleStatus.Arrived,(await participant.ReadAsync(assigned,tripId,default))!.Status);
                var login = await verify.Set<LoginSession>().SingleAsync(x => x.Id == assigned.SessionId);
                login.Revoke(Now.AddSeconds(3));
                await verify.SaveChangesAsync();
                Assert.Null(await participant.ReadAsync(assigned,tripId,default));
                Assert.Equal(401,await Arrive(assigned,3,true,true));
                var revokedReplay = await Assert.ThrowsAsync<AppFault>(()=>ArriveCommand(assigned,2,arrivalKey,true));
                Assert.Equal(404,revokedReplay.Status);
            }
        }
        finally { if (created) await setup.Database.EnsureDeletedAsync(); }
    }

    // Test-only arrival policy; actual MAP/owner evidence still required.
    private sealed class ControlledArrival(Guid tripId, Guid captainId, bool approved) : ITripArrivalAuthority
    {
        public Task<bool> CanArriveAsync(AuthenticatedActor actor, TripArrivalFacts facts, CancellationToken ct)
        {
            Assert.Equal(tripId,facts.TripId);
            Assert.Equal(captainId,facts.CaptainId);
            Assert.Equal(captainId,actor.Id);
            Assert.Equal(2,facts.TripVersion);
            Assert.Equal(2,facts.DutyVersion);
            Assert.Equal(new GeoCoordinate(15.35,44.2),facts.CanonicalPickup);
            return Task.FromResult(approved);
        }
    }

    // Controlled boundary, no production PAY authority claimed.
    private sealed class ControlledPayment(Guid payment) : ITripBookingPaymentAuthority
    {
        public Task<bool> IsCashMethodAllowedAsync(AuthenticatedActor actor,Guid paymentMethodId,CancellationToken ct)
            => Task.FromResult(actor.Role == "rider" && paymentMethodId == payment);
    }
    private sealed class UnusedTripFacts : IRiderCouponTripFactsSource
    {
        public Task<RiderCouponTripFacts> ReadAsync(Guid riderId,CancellationToken ct)
            => throw new InvalidOperationException("Plain booking must not infer coupon eligibility.");
    }
    private sealed class UnusedEligibility : IFleetEligibilitySource
    {
        public Task<FleetEligibility?> GetAsync(Guid captainId,CancellationToken ct)
            => throw new InvalidOperationException("Category fence must not infer captain approval.");
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now.AddSeconds(3);
    }
}
