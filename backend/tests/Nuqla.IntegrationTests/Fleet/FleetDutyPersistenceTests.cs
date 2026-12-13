using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence.Configurations;
using Npgsql;

namespace Nuqla.IntegrationTests.Fleet;

public sealed class FleetDutyPersistenceTests
{
    private static readonly string Schema = "fleet_cap02_" + Guid.NewGuid().ToString("N");
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 3, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    private sealed class FleetContext(DbContextOptions<FleetContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder builder) =>
            FleetDutyConfiguration.Configure(builder.Entity<FleetDutyRecord>(), Schema);
    }
    private static FleetContext Open(string connection) =>
        new(new DbContextOptionsBuilder<FleetContext>().UseNpgsql(connection).Options);

    // This test uses the real fleet persistence mapping and separate PostgreSQL sessions.
    // It does not claim the pending production migration or HTTP routes are implemented.
    [PostgresFact]
    public async Task DurableStateAndDatabaseConstraintsRejectConcurrentOrDuplicateAssignments()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw), "An isolated PostgreSQL database is mandatory in CI.");
        var connection = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", connection.Database ?? "", StringComparison.Ordinal);
        var cs = connection.ConnectionString;
        var captain = Guid.NewGuid();
        var secondCaptain = Guid.NewGuid();
        var category = Guid.NewGuid();
        var vehicle = new FleetVehicle(Guid.NewGuid(), captain, category, 4, VehicleApproval.Approved);
        var secondVehicle = new FleetVehicle(Guid.NewGuid(), secondCaptain, category, 4, VehicleApproval.Approved);
        var trip = Guid.NewGuid();
        var ct = CancellationToken.None;
        try
        {
            await using (var setup = Open(cs))
            {
                var script = setup.Database.GenerateCreateScript();
                await setup.Database.ExecuteSqlRawAsync(script, ct);
                var store = new EfFleetDutyStore(setup);
                foreach (var (id, car) in new[] { (captain, vehicle), (secondCaptain, secondVehicle) })
                {
                    var duty = await store.LoadAsync(id, ct);
                    duty.GoOnline(1, true, car, Now);
                    await store.StageAsync(duty, 1, ct);
                }
                await setup.SaveChangesAsync(ct);
            }

            await using (var left = Open(cs))
            await using (var right = Open(cs))
            {
                var leftStore = new EfFleetDutyStore(left);
                var rightStore = new EfFleetDutyStore(right);
                var first = await leftStore.LoadAsync(captain, ct);
                var second = await rightStore.LoadAsync(captain, ct);
                Assert.Equal(first.Snapshot, second.Snapshot);
                first.Assign(2, trip, true, vehicle, category, 1, Now, Limit);
                second.Assign(2, Guid.NewGuid(), true, vehicle, category, 1, Now, Limit);
                await leftStore.StageAsync(first, 2, ct);
                await rightStore.StageAsync(second, 2, ct);
                async Task<bool> Commit(FleetContext context)
                {
                    try { await context.SaveChangesAsync(ct); return true; }
                    catch (DbUpdateConcurrencyException) { return false; }
                }
                var results = await Task.WhenAll(Commit(left), Commit(right));
                Assert.Single(results, x => x);
            }

            Guid winner;
            await using (var verify = Open(cs))
            {
                var duty = await new EfFleetDutyStore(verify).LoadAsync(captain, ct);
                Assert.Equal(DutyState.Busy, duty.Snapshot.State);
                Assert.Equal(3L, duty.Snapshot.Version);
                Assert.Equal(vehicle.Id, duty.Snapshot.VehicleId);
                winner = duty.Snapshot.AssignedTrip ?? throw new InvalidOperationException("Missing trip.");
            }
            await using (var duplicate = Open(cs))
            {
                var store = new EfFleetDutyStore(duplicate);
                var duty = await store.LoadAsync(secondCaptain, ct);
                duty.Assign(2, winner, true, secondVehicle, category, 1, Now, Limit);
                await store.StageAsync(duty, 2, ct);
                var error = await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync(ct));
                Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
            }
            await using (var verify = Open(cs))
            {
                var duty = await new EfFleetDutyStore(verify).LoadAsync(secondCaptain, ct);
                Assert.Equal(DutyState.Online, duty.Snapshot.State);
                Assert.Null(duty.Snapshot.AssignedTrip);
                Assert.Equal(2L, duty.Snapshot.Version);
            }
        }
        finally
        {
            // This random schema belongs only to this test, on a verified *_test database.
            await using var cleanup = new NpgsqlConnection(cs);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    [Fact]
    public async Task NonCaptainCannotReachStorageOrEligibility()
    {
        // Role rejection must occur before any database connection is opened.
        var service = new FleetDutyService(null!, null!, null!, TimeProvider.System);
        foreach (var role in new[] { "rider", "control", "unknown" })
        {
            var actor = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), role, []);
            var fault = await Assert.ThrowsAsync<AppFault>(() =>
                service.SetAvailabilityAsync(actor, new Availability("online"), 1, CancellationToken.None));
            Assert.Equal(403, fault.Status);
            fault = await Assert.ThrowsAsync<AppFault>(() =>
                service.SetHomewardAsync(actor, new HomewardMode(new GeoPoint(15, 44), Now, true), 1, CancellationToken.None));
            Assert.Equal(403, fault.Status);
        }
    }
}
