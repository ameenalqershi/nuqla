using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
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
            quote.BindRouteEvidence(new(zone,1,10000,zone,1,10000,2,15.35,44.2,15.4,44.3,Now));
            quote.MarkConsumed(tripId,Now.AddSeconds(1));
            setup.AddRange(tariff,quote,TripLifecycle.CreateSearching(tripId,rider,Guid.NewGuid(),quote));
            await setup.SaveChangesAsync();

            await using (var db = Open())
            {
                var p = new TripDispatchParticipant(db,clock);
                var facts = Assert.IsType<DispatchableTripFacts>(await p.ReadDispatchableAsync(tripId,default));
                Assert.Equal(rider,facts.RiderId);
                Assert.Equal(category,facts.CategoryId);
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
                    p.StageAssignmentAsync(tripId,1,captain,offer,Now.AddSeconds(2),default));
                await using var wrong = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(Guid.NewGuid()),default);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    p.StageAssignmentAsync(tripId,1,captain,offer,Now.AddSeconds(2),default));
            }
            await using (var db = Open())
            {
                await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId),default);
                var p = new TripDispatchParticipant(db,clock);
                Assert.Equal(2,await p.StageAssignmentAsync(tripId,1,captain,offer,Now.AddSeconds(2),default));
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
                    await new TripDispatchParticipant(db,clock).StageAssignmentAsync(tripId,1,actor,offerId,Now.AddSeconds(2),default);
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
                var login = await verify.Set<LoginSession>().SingleAsync(x => x.Id == assigned.SessionId);
                login.Revoke(Now.AddSeconds(3));
                await verify.SaveChangesAsync();
                Assert.Null(await participant.ReadAsync(assigned,tripId,default));
            }
        }
        finally { if (created) await setup.Database.EnsureDeletedAsync(); }
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now.AddSeconds(3);
    }
}
