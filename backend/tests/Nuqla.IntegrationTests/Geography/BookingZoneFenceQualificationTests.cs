using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;
using Nuqla.Infrastructure.Promotions;

namespace Nuqla.IntegrationTests.Geography;

// Qualification of actual persisted quote, coupon-binding lookup, duty and zone
// participants on the serial migration chain. Not a production TRP/DSP workflow;
// captain approval and trip facts remain controlled external authority inputs.
public sealed class BookingZoneFenceQualificationTests
{
    [PostgresFact]
    public async Task Stale_zone_rolls_back_quote_consumption_and_assignment_together()
    {
        var raw=Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs=new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test",cs.Database??"",StringComparison.Ordinal);
        cs.Database="nuqla_booking_zone_"+Guid.NewGuid().ToString("N")+"_test";
        var options=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options,cs.ConnectionString);
        NuqlaDbContext Context()=>new(options.Options);
        var now=new DateTimeOffset(2026,12,13,4,0,0,TimeSpan.Zero);
        var clock=new Clock(now);
        var actor=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"rider",[]);
        var captain=Guid.NewGuid();
        var category=new FleetCategory(Guid.NewGuid(),"Test category",4,true,null);
        var zone=new ServiceZone(Guid.NewGuid(),Guid.NewGuid(),"Test zone",
            [new(15,44),new(15,45),new(16,45),new(16,44)],true,10000);
        var vehicle=new RegisteredVehicle(Guid.NewGuid(),captain,category,"Make","Model","Test","White",4,2020);
        vehicle.Review(1,true,category,true);
        var duty=new CaptainDuty(captain);
        duty.GoOnline(1,true,vehicle.Eligibility(category,true),now);
        var fare=new ResolvedFareContext(Guid.NewGuid(),Guid.NewGuid(),zone.Id,category.Id,4,
            1500,90,false,new(zone.Id,1,10000,zone.Id,1,10000,category.Version,15.3,44.2,15.4,44.3,now));
        var tripId=Guid.NewGuid();
        var created=false;
        PricingService Pricing(NuqlaDbContext db)
        {
            var repo=new PricingRepository(db);
            var promotions=new PromotionRepository(db,new TripFacts(),
                new CouponQuoteFactsAdapter(new CouponFareFactsReader(repo,clock)));
            var bindings=new CouponQuoteBindingStore(db);
            var coupon=new PersistedCouponBookingParticipant(
                new CouponBookingService(promotions,clock,DiscountRounding.NearestTiesUp),bindings);
            return new(repo,new EfUnitOfWork(db),clock,new PromotionBookingCouponGuard(bindings,coupon));
        }
        async Task<Guid> Issue(ResolvedFareContext facts)
        {
            await using var db=Context();
            return (await Pricing(db).IssueVerifiedAsync(actor,facts,TimeSpan.FromMinutes(5),TimeSpan.FromMinutes(1),default)).Id;
        }
        async Task Stage(NuqlaDbContext db,Guid quoteId,ResolvedFareContext facts)
        {
            // Pricing and real binding lookup acquire pricing -> promotions.
            await Pricing(db).ConsumeVerifiedForBookingAsync(actor,quoteId,tripId,facts,1,TimeSpan.FromMinutes(1),default);
            var fleetKey=FleetTransaction.LockKey;
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({fleetKey},0))");
            var catalog=new EfFleetCatalogStore(db);
            var fleet=new FleetDispatchService(catalog,new EfFleetDutyStore(db),
                new CatalogEligibilitySource(catalog,new Approval(captain,vehicle.Id)),clock);
            await fleet.StageAssignmentAsync(captain,tripId,category.Id,1,duty.Snapshot.Version,TimeSpan.FromMinutes(1),default);
            var zoneKey=ZoneCatalogTransaction.LockKey;
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({zoneKey},0))");
            var e=facts.Evidence!;
            await new ZoneEvidenceGuard(new ZoneRepository(db),new PostgresZoneCatalogReadFence(db))
                .RequireCurrentAsync([
                    new(new(e.PickupLatitude,e.PickupLongitude),e.PickupZoneId,e.PickupZoneVersion,e.PickupMultiplier),
                    new(new(e.DestinationLatitude,e.DestinationLongitude),e.DestinationZoneId,e.DestinationZoneVersion,e.DestinationMultiplier)
                ],default);
        }
        try
        {
            await using(var seed=Context())
            {
                await seed.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                created=true;
                await DatabaseMigrator.MigrateAsync(seed);
                await using var tx=await new EfUnitOfWork(seed).BeginAsync(ZoneCatalogTransaction.LockKey,default);
                seed.AddRange(category,vehicle,new FleetDutyRecord(duty),
                    new UserAccount(captain,IdentityTestHost.Phone(),"captain",now),
                    new UserAccount(actor.Id,IdentityTestHost.Phone(),"rider",now),
                    new FareTariff(Guid.NewGuid(),zone.Id,category.Id,1,100,200,60,0,30,15000,1250,now,true));
                new ZoneRepository(seed).Add(zone);
                await tx.CommitAsync(default);
            }
            var stale=await Issue(fare);
            await using(var update=Context())
            await using(var tx=await new EfUnitOfWork(update).BeginAsync(ZoneCatalogTransaction.LockKey,default))
            {
                var zones=new ZoneRepository(update);
                var original=await zones.GetAsync(zone.Id,default);
                Assert.NotNull(original);
                zones.Replace(original.Revise(original.CityId,"Revised",original.Polygon,true,10000));
                await tx.CommitAsync(default);
            }
            await using(var booking=Context())
            await using(var tx=await new EfUnitOfWork(booking).BeginAsync(PricingService.TariffLock,default))
            {
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Stage(booking,stale,fare))).Status);
                // Force pending changes to DB, then dispose without commit:
                // demonstrate database rollback, not merely discard in-memory changes.
                await booking.SaveChangesAsync();
                var staged=await booking.Set<FareQuote>().SingleAsync(q=>q.Id==stale);
                Assert.Equal(tripId,staged.ConsumedBookingId);
            }
            await using(var verify=Context())
            {
                Assert.Null((await new PricingRepository(verify).FindQuoteAsync(actor.Id,stale,default))!.ConsumedBookingId);
                Assert.Equal(DutyState.Online,(await new EfFleetDutyStore(verify).ReadAsync(captain,default)).Snapshot.State);
            }
            var current=fare with {Evidence=new(zone.Id,2,10000,zone.Id,2,10000,category.Version,15.3,44.2,15.4,44.3,now)};
            var fresh=await Issue(current);
            await using(var booking=Context())
            await using(var tx=await new EfUnitOfWork(booking).BeginAsync(PricingService.TariffLock,default))
            {
                await Stage(booking,fresh,current);
                await tx.CommitAsync(default);
            }
            await using(var verify=Context())
            {
                Assert.Equal(tripId,(await new PricingRepository(verify).FindQuoteAsync(actor.Id,fresh,default))!.ConsumedBookingId);
                var assigned=(await new EfFleetDutyStore(verify).ReadAsync(captain,default)).Snapshot;
                Assert.Equal(DutyState.Busy,assigned.State);
                Assert.Equal(tripId,assigned.AssignedTrip);
                Assert.Null((await new PricingRepository(verify).FindQuoteAsync(actor.Id,stale,default))!.ConsumedBookingId);
            }
        }
        finally
        {
            if(created){await using var cleanup=Context(); await cleanup.Database.EnsureDeletedAsync();}
        }
    }
    private sealed class Clock(DateTimeOffset now):TimeProvider
    {public override DateTimeOffset GetUtcNow()=>now;}
    private sealed class Approval(Guid captain,Guid vehicle):IFleetApprovalAuthority
    {
        public Task<bool> CaptainApprovedAsync(Guid captainId,CancellationToken ct)=>Task.FromResult(captainId==captain);
        public Task<bool> VehicleDocumentsVerifiedAsync(Guid captainId,Guid vehicleId,long detailsVersion,CancellationToken ct)=>
            Task.FromResult(captainId==captain&&vehicleId==vehicle&&detailsVersion==1);
    }
    private sealed class TripFacts:IRiderCouponTripFactsSource
    {
        public Task<RiderCouponTripFacts> ReadAsync(Guid riderId,CancellationToken ct)=>Task.FromResult(new RiderCouponTripFacts(riderId,0,false));
    }
}
