using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Nuqla.Api.Fleet;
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
        protected override void OnModelCreating(ModelBuilder builder)
        {
            FleetDutyConfiguration.Configure(builder.Entity<FleetDutyRecord>(), Schema);
            FleetCatalogConfiguration.Configure(builder, Schema);
        }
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

    [PostgresFact]
    public async Task CatalogPersistsOwnershipAndRechecksCategoryAndDocumentRevision()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw), "An isolated PostgreSQL database is mandatory in CI.");
        var connection = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", connection.Database ?? "", StringComparison.Ordinal);
        var cs = connection.ConnectionString;
        var ct = CancellationToken.None;
        var categoryId = Guid.NewGuid();
        var captainId = Guid.NewGuid();
        var actor = new AuthenticatedActor(captainId, Guid.NewGuid(), "captain", []);
        var other = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var control = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "control", ["cap-02.updateCategory"]);
        var input = new VehicleInput(categoryId, "Make", "Model", "1234", "White", 4, 2020);
        var authority = new TestApprovalAuthority(captainId);
        Guid vehicleId;
        try
        {
            await using (var db = Open(cs))
            {
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
                db.Add(new FleetCategory(categoryId, "Economy", 4, true, null));
                await db.SaveChangesAsync(ct);
                var store = new EfFleetCatalogStore(db);
                var service = new FleetCatalogService(store, new EfFleetDutyStore(db), new TestWork(db));
                var fault = await Assert.ThrowsAsync<AppFault>(() => service.UpdateOwnVehicleAsync(other, input, 1, ct));
                Assert.Equal(403, fault.Status);
                var created = await service.UpdateOwnVehicleAsync(actor, input, 1, ct);
                vehicleId = created.Id;
                Assert.Equal(captainId, created.CaptainId);
                Assert.Equal("pending", created.Status);
                Assert.Equal(2L, created.Version);
                var admin = new ScopedFleetCategoryCommand(store, new EfFleetDutyStore(db), new TestWork(db),
                    new TestCategoryAuthority(control.Id, categoryId));
                var denied = await Assert.ThrowsAsync<AppFault>(() => admin.ExecuteAsync(actor, categoryId, 1,
                    new VehicleCategoryInput("Economy", 4, false), ct));
                Assert.Equal(403, denied.Status);
            }

            await using (var db = Open(cs))
            {
                var store = new EfFleetCatalogStore(db);
                var vehicle = await store.VehicleForCaptainAsync(captainId, ct) ?? throw new InvalidOperationException("Missing vehicle.");
                var category = await store.CategoryAsync(categoryId, ct) ?? throw new InvalidOperationException("Missing category.");
                var source = new CatalogEligibilitySource(store, authority);
                authority.Approved = true;
                authority.VerifiedVehicle = vehicleId;
                authority.VerifiedDetailsVersion = 2;
                Assert.Equal(VehicleApproval.Pending, (await source.GetAsync(captainId, ct))!.Vehicle!.Approval);
                vehicle.Review(2, true, category, true);
                await db.SaveChangesAsync(ct);
                Assert.Equal(VehicleApproval.Approved, (await source.GetAsync(captainId, ct))!.Vehicle!.Approval);
                authority.VerifiedDetailsVersion = 0;
                Assert.Equal(VehicleApproval.Disabled, (await source.GetAsync(captainId, ct))!.Vehicle!.Approval);
                authority.VerifiedDetailsVersion = 2;
                var dutyStore = new EfFleetDutyStore(db);
                var duty = await dutyStore.LoadAsync(captainId, ct);
                duty.GoOnline(1, true, vehicle.Eligibility(category, true), Now);
                await dutyStore.StageAsync(duty, 1, ct);
                await db.SaveChangesAsync(ct);
                var service = new FleetCatalogService(store, dutyStore, new TestWork(db));
                var busy = await Assert.ThrowsAsync<AppFault>(() => service.UpdateOwnVehicleAsync(actor, input with { Plate = "changed" }, 3, ct));
                Assert.Equal(409, busy.Status);
                Assert.Equal("1234", vehicle.Plate);
                var review = new TestCategoryAuthority(control.Id, categoryId);
                var admin = new ScopedFleetCategoryCommand(store, dutyStore, new TestWork(db), review);
                review.Allow = false;
                var rejected = await Assert.ThrowsAsync<AppFault>(() => admin.ExecuteAsync(control, categoryId, 1,
                    new VehicleCategoryInput("Economy", 4, true, "Revised requirements"), ct));
                Assert.Equal(403, rejected.Status);
                Assert.Equal(1L, (await store.ReadCategoryAsync(categoryId, ct))!.Version);
                review.Allow = true;
                var changed = await admin.ExecuteAsync(control, categoryId, 1,
                    new VehicleCategoryInput("Economy", 4, true, "Revised requirements"), ct);
                Assert.Equal(2L, changed.Version);
                Assert.Equal(1, review.Authorized);
                Assert.Equal(1L, review.Change!.ExpectedVersion);
                Assert.Equal("Revised requirements", review.Change.After.VehicleRequirements);
            }

            await using (var db = Open(cs))
            {
                var store = new EfFleetCatalogStore(db);
                var source = new CatalogEligibilitySource(store, authority);
                Assert.Equal(VehicleApproval.Disabled, (await source.GetAsync(captainId, ct))!.Vehicle!.Approval);
                var dutyStore = new EfFleetDutyStore(db);
                var duty = await dutyStore.LoadAsync(captainId, ct);
                duty.GoOffline(2);
                await dutyStore.StageAsync(duty, 2, ct);
                await db.SaveChangesAsync(ct);
                var service = new FleetCatalogService(store, dutyStore, new TestWork(db));
                var stale = await Assert.ThrowsAsync<AppFault>(() => service.UpdateOwnVehicleAsync(actor, input, 1, ct));
                Assert.Equal(412, stale.Status);
                var updated = await service.UpdateOwnVehicleAsync(actor, input with { Plate = "9876" }, 3, ct);
                Assert.Equal(vehicleId, updated.Id);
                Assert.Equal("pending", updated.Status);
                Assert.Equal(4L, updated.Version);
                Assert.Equal(VehicleApproval.Disabled, (await source.GetAsync(captainId, ct))!.Vehicle!.Approval);
            }
            await using (var db = Open(cs))
            {
                var store = new EfFleetCatalogStore(db);
                var vehicle = await store.VehicleForCaptainAsync(captainId, ct);
                Assert.NotNull(vehicle);
                Assert.Equal("9876", vehicle.Plate);
                Assert.Equal(4L, vehicle.DetailsVersion);
                Assert.Equal(VehicleApproval.Pending, vehicle.Approval);
                var duplicate = new RegisteredVehicle(Guid.NewGuid(), captainId, (await store.CategoryAsync(categoryId, ct))!,
                    "Make", "Other", "other", "Blue", 4, 2020);
                store.Add(duplicate);
                var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(ct));
                Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
            }
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(cs);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    [PostgresFact]
    public async Task DispatchCandidatesAndAssignmentParticipateInCallerTransaction()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw), "An isolated PostgreSQL database is mandatory in CI.");
        var connection = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", connection.Database ?? "", StringComparison.Ordinal);
        var cs = connection.ConnectionString;
        var ct = CancellationToken.None;
        var captain = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var trip = Guid.NewGuid();
        var authority = new TestApprovalAuthority(captain) { Approved = true, VerifiedDetailsVersion = 1 };
        var clock = new TestClock { Now = Now };
        try
        {
            await using (var db = Open(cs))
            {
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
                var category = new FleetCategory(categoryId, "Economy", 4, true, null);
                var vehicle = new RegisteredVehicle(Guid.NewGuid(), captain, category, "Make", "Model", "1234", "White", 4, 2020);
                vehicle.Review(1, true, category, true);
                authority.VerifiedVehicle = vehicle.Id;
                db.Add(category); db.Add(vehicle);
                var duty = new CaptainDuty(captain);
                duty.GoOnline(1, true, vehicle.Eligibility(category, true), Now);
                db.Add(new FleetDutyRecord(duty));
                await db.SaveChangesAsync(ct);
            }
            FleetDispatchService Service(FleetContext db)
            {
                var catalog = new EfFleetCatalogStore(db);
                return new(catalog, new EfFleetDutyStore(db), new CatalogEligibilitySource(catalog, authority), clock);
            }
            await using (var db = Open(cs))
            {
                var service = Service(db);
                var capacity = await service.ResolveCategoryAsync(categoryId, 4, ct);
                Assert.Equal(4, capacity.Seats);
                Assert.Equal("Economy", capacity.Name);
                var overflow = await Assert.ThrowsAsync<AppFault>(() => service.ResolveCategoryAsync(categoryId, 5, ct));
                Assert.Equal(409, overflow.Status);
                var candidate = Assert.Single((await service.FindCandidatesAsync(categoryId, 4, null, 10, Limit, ct)).Candidates);
                Assert.Equal(captain, candidate.CaptainId);
                Assert.Equal(2L, candidate.DutyVersion);
                authority.OnVerify = () => clock.Now = Now.Add(Limit);
                Assert.Empty((await service.FindCandidatesAsync(categoryId, 4, null, 10, Limit, ct)).Candidates);
                authority.OnVerify = null;
                clock.Now = Now.Add(Limit);
                Assert.Empty((await service.FindCandidatesAsync(categoryId, 4, null, 10, Limit, ct)).Candidates);
                clock.Now = Now;
                // A participant cannot write outside its caller transaction, nor
                // under a different advisory key. It must never acquire the fleet
                // lock itself (which would violate the agreed ordering).
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    service.StageAssignmentAsync(captain, trip, categoryId, 4, 2, Limit, ct));
                await using (var wrongLock = await new TestWork(db).BeginAsync("fleet:test-wrong-lock", ct))
                {
                    await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        service.StageAssignmentAsync(captain, trip, categoryId, 4, 2, Limit, ct));
                    await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        service.StageAcceptedLocationAsync(captain, Now, ct));
                }
                await using var transaction = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                Assert.False(await service.StageAcceptedLocationAsync(captain, Now, ct));
                var future = await Assert.ThrowsAsync<AppFault>(() => service.StageAcceptedLocationAsync(captain, Now.AddSeconds(1), ct));
                Assert.Equal(400, future.Status);
                var evidence = new FleetAssignmentEvidence(candidate.VehicleId, capacity.Version, candidate.DutyVersion);
                var staleCategory = await Assert.ThrowsAsync<AppFault>(() =>
                    service.StageAssignmentAsync(captain, trip, categoryId, 4, evidence with { CategoryVersion = 2 }, Limit, ct));
                Assert.Equal(412, staleCategory.Status);
                var wrongVehicle = await Assert.ThrowsAsync<AppFault>(() =>
                    service.StageAssignmentAsync(captain, trip, categoryId, 4, evidence with { VehicleId = Guid.NewGuid() }, Limit, ct));
                Assert.Equal(409, wrongVehicle.Status);
                var staleDuty = await Assert.ThrowsAsync<AppFault>(() =>
                    service.StageAssignmentAsync(captain, trip, categoryId, 4, evidence with { DutyVersion = 1 }, Limit, ct));
                Assert.Equal(412, staleDuty.Status);
                var assigned = await service.StageAssignmentAsync(captain, trip, categoryId, 4, evidence, Limit, ct);
                Assert.Equal(DutyState.Busy, assigned.State);
                // Flush, then dispose without commit to prove the caller controls atomicity.
                await db.SaveChangesAsync(ct);
            }
            await using (var db = Open(cs))
            {
                var service = Service(db);
                Assert.Single((await service.FindCandidatesAsync(categoryId, 4, null, 10, Limit, ct)).Candidates);
                await using var transaction = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                await service.StageAssignmentAsync(captain, trip, categoryId, 4, 2, Limit, ct);
                await transaction.CommitAsync(ct);
            }
            await using (var db = Open(cs))
            {
                var service = Service(db);
                Assert.Empty((await service.FindCandidatesAsync(categoryId, 4, null, 10, Limit, ct)).Candidates);
                authority.Approved = false;
                await using var transaction = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                var wrong = await Assert.ThrowsAsync<AppFault>(() => service.StageCompletionAsync(captain, Guid.NewGuid(), 3, Limit, ct));
                Assert.Equal(409, wrong.Status);
                var completed = await service.StageCompletionAsync(captain, trip, 3, Limit, ct);
                Assert.Equal(DutyState.Offline, completed.State);
                Assert.Null(completed.AssignedTrip);
                await transaction.CommitAsync(ct);
            }
            await using (var db = Open(cs))
            {
                var duty = await new EfFleetDutyStore(db).LoadAsync(captain, ct);
                Assert.Equal(4L, duty.Snapshot.Version);
                Assert.Equal(DutyState.Offline, duty.Snapshot.State);
                await using var transaction = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                Assert.False(await Service(db).StageAcceptedLocationAsync(captain, Now, ct));
            }

            // Pricing can re-read a category in the same request scope after a
            // different transaction changed it. EF's tracked identity map must
            // not silently return the original revision.
            await using (var reader = Open(cs))
            {
                var catalog = new EfFleetCatalogStore(reader);
                var tracked = await catalog.CategoryAsync(categoryId, ct);
                Assert.NotNull(tracked);
                Assert.Equal(1L, (await Service(reader).ResolveCategoryAsync(categoryId, 4, ct)).Version);
                await using (var writer = Open(cs))
                {
                    await using var transaction = await new TestWork(writer).BeginAsync(FleetTransaction.LockKey, ct);
                    var changed = await new EfFleetCatalogStore(writer).CategoryAsync(categoryId, ct);
                    Assert.NotNull(changed);
                    changed.Update(1, "Economy revised", 4, true, null);
                    await transaction.CommitAsync(ct);
                }
                Assert.Equal(1L, tracked.Version);
                var refreshed = await Service(reader).ResolveCategoryAsync(categoryId, 4, ct);
                Assert.Equal(2L, refreshed.Version);
                Assert.Equal("Economy revised", refreshed.Name);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    Service(reader).RequireCurrentCategoryAsync(categoryId, 4, 2, ct));
                await using var fence = await new TestWork(reader).BeginAsync(FleetTransaction.LockKey, ct);
                var stale = await Assert.ThrowsAsync<AppFault>(() =>
                    Service(reader).RequireCurrentCategoryAsync(categoryId, 4, 1, ct));
                Assert.Equal(412, stale.Status);
                Assert.Equal(2L, (await Service(reader).RequireCurrentCategoryAsync(categoryId, 4, 2, ct)).Version);
                await using (var independent = new NpgsqlConnection(cs))
                {
                    await independent.OpenAsync(ct);
                    await using var independentTx = await independent.BeginTransactionAsync(ct);
                    using var identifiers = new NpgsqlCommandBuilder();
                    var table = identifiers.QuoteIdentifier(Schema) + ".vehicle_categories";
                    await using var competing = new NpgsqlCommand("LOCK TABLE " + table + " IN ROW EXCLUSIVE MODE NOWAIT", independent, independentTx);
                    var blocked = await Assert.ThrowsAsync<PostgresException>(() => competing.ExecuteNonQueryAsync(ct));
                    Assert.Equal(PostgresErrorCodes.LockNotAvailable, blocked.SqlState);
                    await independentTx.RollbackAsync(ct);
                }
                var capacityDenied = await Assert.ThrowsAsync<AppFault>(() =>
                    Service(reader).RequireCurrentCategoryAsync(categoryId, 5, 2, ct));
                Assert.Equal(409, capacityDenied.Status);
                await fence.CommitAsync(ct);
            }
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(cs);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    [PostgresFact]
    public async Task AutomaticResumeAndRevocationRequireCurrentEligibilityAndPreserveActiveTrip()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        var connection = cs.ConnectionString;
        var ct = CancellationToken.None;
        var captain = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var trip = Guid.NewGuid();
        var clock = new TestClock { Now = Now };
        var authority = new TestApprovalAuthority(captain) { Approved = true, VerifiedDetailsVersion = 1 };
        try
        {
            await using (var db = Open(connection))
            {
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
                var category = new FleetCategory(categoryId, "Economy", 4, true, null);
                var vehicle = new RegisteredVehicle(Guid.NewGuid(), captain, category, "Make", "Model", "1234", "White", 4, 2020);
                vehicle.Review(1, true, category, true);
                authority.VerifiedVehicle = vehicle.Id;
                var duty = new CaptainDuty(captain);
                duty.GoOnline(1, true, vehicle.Eligibility(category, true), Now);
                duty.StartBreak(2, Now, Now.AddMinutes(5), BreakResume.Automatic);
                db.AddRange(category, vehicle, new FleetDutyRecord(duty));
                // Manual break must not be discovered by the automatic worker.
                var manualCaptain = Guid.NewGuid();
                var manualVehicle = new FleetVehicle(Guid.NewGuid(), manualCaptain, categoryId, 4, VehicleApproval.Approved);
                var manual = new CaptainDuty(manualCaptain);
                manual.GoOnline(1, true, manualVehicle, Now);
                manual.StartBreak(2, Now, Now.AddMinutes(5), BreakResume.Manual);
                db.Add(new FleetDutyRecord(manual));
                await db.SaveChangesAsync(ct);
            }
            FleetDispatchService Service(FleetContext db)
            {
                var catalog = new EfFleetCatalogStore(db);
                return new(catalog, new EfFleetDutyStore(db), new CatalogEligibilitySource(catalog, authority), clock);
            }
            await using (var db = Open(connection))
            {
                var batch = new FleetAutoResumeBatch(new EfFleetDutyStore(db), Service(db), new TestWork(db), clock);
                Assert.Equal(new AutoResumePage(0, 0, null), await batch.RunAsync(null, 1, Limit, ct));
            }
            clock.Now = Now.AddMinutes(5);
            await using (var db = Open(connection))
            {
                await using var transaction = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                var service = Service(db);
                Assert.False(await service.StageAutoResumeAsync(captain, Limit, ct)); // stale presence
                Assert.True(await service.StageAcceptedLocationAsync(captain, clock.Now, ct));
                await transaction.CommitAsync(ct);
            }
            authority.Approved = false;
            await using (var db = Open(connection))
            {
                await using var transaction = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                Assert.False(await Service(db).StageAutoResumeAsync(captain, Limit, ct));
                await transaction.CommitAsync(ct);
            }
            authority.Approved = true;
            await using (var db = Open(connection))
            {
                await using var tx = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                authority.OnVerify = () => clock.Now = Now.AddMinutes(5) + Limit;
                Assert.False(await Service(db).StageAutoResumeAsync(captain, Limit, ct));
                authority.OnVerify = null;
                clock.Now = Now.AddMinutes(5);
                await tx.CommitAsync(ct);
            }
            await using (var db = Open(connection))
            {
                var batch = new FleetAutoResumeBatch(new EfFleetDutyStore(db), Service(db), new TestWork(db), clock);
                Assert.Equal(new AutoResumePage(1, 1, null), await batch.RunAsync(null, 1, Limit, ct));
                Assert.Equal(new AutoResumePage(0, 0, null), await batch.RunAsync(null, 1, Limit, ct));
            }
            await using (var db = Open(connection))
            {
                await using var transaction = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                var service = Service(db);
                Assert.False(await service.StageAutoResumeAsync(captain, Limit, ct));
                Assert.False(await service.StageEligibilityRevocationAsync(captain, ct));
                var assigned = await service.StageAssignmentAsync(captain, trip, categoryId, 1, 5, Limit, ct);
                Assert.Equal(6L, assigned.Version);
                await transaction.CommitAsync(ct);
            }
            authority.Approved = false;
            await using (var db = Open(connection))
            {
                await using var transaction = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                var service = Service(db);
                Assert.False(await service.StageEligibilityRevocationAsync(captain, ct));
                var stillBusy = (await new EfFleetDutyStore(db).ReadAsync(captain, ct)).Snapshot;
                Assert.Equal(trip, stillBusy.AssignedTrip);
                Assert.Equal(DutyState.Busy, stillBusy.State);
                Assert.Equal(DutyState.Offline, (await service.StageCompletionAsync(captain, trip, 6, Limit, ct)).State);
                await transaction.CommitAsync(ct);
            }
            authority.Approved = true;
            await using (var db = Open(connection))
            {
                var catalog = new EfFleetCatalogStore(db);
                var service = new FleetDutyService(new EfFleetDutyStore(db), new CatalogEligibilitySource(catalog, authority), new TestWork(db), clock);
                var actor = new AuthenticatedActor(captain, Guid.NewGuid(), "captain", []);
                Assert.Equal(DutyState.Online, (await service.SetAvailabilityAsync(actor, new Availability("online"), 7, ct)).State);
            }
            authority.VerifiedDetailsVersion = 0;
            await using (var db = Open(connection))
            {
                await using var transaction = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                Assert.True(await Service(db).StageEligibilityRevocationAsync(captain, ct));
                await transaction.CommitAsync(ct);
            }
            await using (var db = Open(connection))
            {
                await using var transaction = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                Assert.False(await Service(db).StageEligibilityRevocationAsync(captain, ct));
                var snapshot = (await new EfFleetDutyStore(db).ReadAsync(captain, ct)).Snapshot;
                Assert.Equal(9L, snapshot.Version);
                Assert.Equal(DutyState.Offline, snapshot.State);
                Assert.Null(snapshot.VehicleId);
                Assert.Null(snapshot.LastHeartbeat);
            }
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(connection);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    [PostgresFact]
    public async Task AutomaticBreakSweepPaginatesAndConcurrentWorkersResumeEachCaptainOnlyOnce()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        var connection = cs.ConnectionString;
        var ct = CancellationToken.None;
        var clock = new TestClock { Now = Now.AddMinutes(5) };
        var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var captains = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).OrderBy(x => x).ToArray();
        var vehicles = new Dictionary<Guid, FleetVehicle>();
        try
        {
            await using (var db = Open(connection))
            {
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
                db.Add(category);
                for (var i = 0; i < captains.Length; i++)
                {
                    var id = captains[i];
                    var vehicle = new RegisteredVehicle(Guid.NewGuid(), id, category, "Make", "Model", $"plate{i}", "White", 4, 2020);
                    vehicle.Review(1, true, category, true);
                    var eligible = vehicle.Eligibility(category, true);
                    vehicles.Add(id, eligible);
                    var duty = new CaptainDuty(id);
                    duty.GoOnline(1, true, eligible, Now);
                    duty.StartBreak(2, Now, Now.AddMinutes(i == 4 ? 10 : 5), i == 3 ? BreakResume.Manual : BreakResume.Automatic);
                    duty.Heartbeat(3, clock.Now);
                    db.AddRange(vehicle, new FleetDutyRecord(duty));
                }
                await db.SaveChangesAsync(ct);
            }
            FleetAutoResumeBatch Batch(FleetContext db)
            {
                var store = new EfFleetDutyStore(db);
                var dispatch = new FleetDispatchService(new EfFleetCatalogStore(db), store,
                    new SweepEligibility(vehicles, captains[0]), clock);
                return new(store, dispatch, new TestWork(db), clock);
            }
            var services = new ServiceCollection();
            services.AddScoped(_ => Open(connection));
            services.AddScoped<IFleetDutyStore>(sp => new EfFleetDutyStore(sp.GetRequiredService<FleetContext>()));
            services.AddScoped<IFleetCatalogStore>(sp => new EfFleetCatalogStore(sp.GetRequiredService<FleetContext>()));
            services.AddScoped<IUnitOfWork>(sp => new TestWork(sp.GetRequiredService<FleetContext>()));
            services.AddScoped<IFleetEligibilitySource>(_ => new SweepEligibility(vehicles, captains[0]));
            services.AddScoped<FleetDispatchService>();
            services.AddSingleton<TimeProvider>(clock);
            var schedule = new FleetAutoResumeSchedule(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(30), 1, Limit);
            services.AddFleetAutoResumeMaintenance(schedule);
            var descriptors = services.ToArray();
            Assert.Throws<InvalidOperationException>(() => services.AddFleetAutoResumeMaintenance(schedule));
            Assert.Equal(descriptors, services.ToArray());
            await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            using var scheduler = new FleetAutoResumeScheduler(provider.GetRequiredService<IServiceScopeFactory>(),
                schedule, clock, NullLogger<FleetAutoResumeScheduler>.Instance);
            var first = await scheduler.RunPageAsync(null, ct);
            Assert.Equal(new AutoResumePage(1, 0, captains[0]), first);
            var second = await scheduler.RunPageAsync(first.NextCursor, ct);
            Assert.Equal(new AutoResumePage(1, 1, captains[1]), second);
            var third = await scheduler.RunPageAsync(second.NextCursor, ct);
            Assert.Equal(new AutoResumePage(1, 1, null), third);
            await using (var db = Open(connection))
                Assert.Equal(new AutoResumePage(1, 0, null), await Batch(db).RunAsync(null, 10, Limit, ct));
            // Reset only the two eligible captains into another due break. Two
            // real independent contexts may discover the same candidates, but
            // the lock and in-transaction recheck allow exactly two resumes.
            await using (var db = Open(connection))
            {
                var store = new EfFleetDutyStore(db);
                await using var tx = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                foreach (var id in captains.Skip(1).Take(2))
                {
                    var duty = await store.LoadAsync(id, ct);
                    duty.StartBreak(5, clock.Now, clock.Now.AddSeconds(1), BreakResume.Automatic);
                    await store.StageAsync(duty, 5, ct);
                }
                await tx.CommitAsync(ct);
            }
            clock.Now = clock.Now.AddSeconds(1);
            await using (var left = Open(connection))
            await using (var right = Open(connection))
            {
                var results = await Task.WhenAll(Batch(left).RunAsync(null, 10, Limit, ct), Batch(right).RunAsync(null, 10, Limit, ct));
                Assert.Equal(2, results.Sum(x => x.Resumed));
            }
            await using (var db = Open(connection))
            {
                var store = new EfFleetDutyStore(db);
                for (var i = 0; i < captains.Length; i++)
                {
                    var snapshot = (await store.ReadAsync(captains[i], ct)).Snapshot;
                    var resumed = i is 1 or 2;
                    Assert.Equal(resumed ? DutyState.Online : DutyState.Break, snapshot.State);
                    Assert.Equal(resumed ? 7L : 4L, snapshot.Version);
                }
            }
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(connection);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    private sealed class SweepEligibility(IReadOnlyDictionary<Guid, FleetVehicle> vehicles, Guid denied) : IFleetEligibilitySource
    {
        public Task<FleetEligibility?> GetAsync(Guid captainId, CancellationToken ct) =>
            Task.FromResult<FleetEligibility?>(vehicles.TryGetValue(captainId, out var vehicle)
                ? new FleetEligibility(captainId != denied, vehicle) : null);
    }

    [PostgresFact]
    public async Task VehicleReviewRequiresScopedDecisionAndCurrentEvidenceAndCallerCommit()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        var connection = cs.ConnectionString;
        var ct = CancellationToken.None;
        var captain = Guid.NewGuid();
        var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var vehicle = new RegisteredVehicle(Guid.NewGuid(), captain, category, "Make", "Model", "plate", "White", 4, 2020);
        var evidence = new TestApprovalAuthority(captain) { Approved = true, VerifiedVehicle = vehicle.Id };
        var authority = new TestDecisionAuthority();
        var actor = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "control", ["cap-02.reviewVehicle"]);
        try
        {
            await using (var db = Open(connection))
            {
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
                db.AddRange(category, vehicle);
                await db.SaveChangesAsync(ct);
            }
            FleetVehicleReviewParticipant Review(FleetContext db) =>
                new(new EfFleetCatalogStore(db), new EfFleetDutyStore(db), evidence, authority);
            await using (var db = Open(connection))
            {
                var service = Review(db);
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.StageAsync(actor, vehicle.Id, 1, new Decision("approve"), ct));
                await using var tx = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.StageAsync(actor with { Permissions = [] }, vehicle.Id, 1, new Decision("approve"), ct))).Status);
                Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.StageAsync(actor, Guid.NewGuid(), 99, new Decision("approve"), ct))).Status);
                authority.Access = true;
                Assert.Equal(412, (await Assert.ThrowsAsync<AppFault>(() => service.StageAsync(actor, vehicle.Id, 99, new Decision("approve"), ct))).Status);
                Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => service.StageAsync(actor, vehicle.Id, 1, new Decision("approve"), ct))).Status);
                evidence.VerifiedDetailsVersion = 1;
                Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.StageAsync(actor, vehicle.Id, 1, new Decision("approve"), ct))).Status);
                authority.Authorized = true;
                var result = await service.StageAsync(actor, vehicle.Id, 1, new Decision("approve", "verified"), ct);
                Assert.Equal("approved", result.Status);
                Assert.Equal(new FleetVehicleReviewFacts(vehicle.Id, captain, 1, 1, category.Id, 1, true, "verified", null), authority.Facts);
                await db.SaveChangesAsync(ct);
                // Deliberately roll back; the participant cannot commit independently.
            }
            await using (var db = Open(connection))
            {
                var current = await new EfFleetCatalogStore(db).VehicleByIdAsync(vehicle.Id, ct);
                Assert.NotNull(current);
                Assert.Equal(VehicleApproval.Pending, current.Approval);
                await using var tx = await new TestWork(db).BeginAsync(FleetTransaction.LockKey, ct);
                await Review(db).StageAsync(actor, vehicle.Id, 1, new Decision("approve", "verified"), ct);
                await tx.CommitAsync(ct);
            }
            await using (var db = Open(connection))
            {
                var current = await new EfFleetCatalogStore(db).VehicleByIdAsync(vehicle.Id, ct);
                Assert.NotNull(current);
                Assert.Equal(VehicleApproval.Approved, current.Approval);
                Assert.Equal(2L, current.Version);
                Assert.Equal(1L, current.DetailsVersion);
            }
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(connection);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    private sealed class TestDecisionAuthority : IFleetVehicleDecisionAuthority
    {
        public bool Access { get; set; }
        public bool Authorized { get; set; }
        public FleetVehicleReviewFacts? Facts { get; private set; }
        public Task<bool> CanAccessAsync(AuthenticatedActor actor, Guid vehicleId, CancellationToken ct) => Task.FromResult(Access);
        public Task<bool> AuthorizeAndStageAuditAsync(AuthenticatedActor actor, FleetVehicleReviewFacts facts, CancellationToken ct)
        {
            Facts = facts;
            return Task.FromResult(Authorized);
        }
    }

    [PostgresFact]
    public async Task ScopedVehicleReadUsesCurrentCommittedRegistration()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        var connection = cs.ConnectionString;
        var ct = CancellationToken.None;
        var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var vehicle = new RegisteredVehicle(Guid.NewGuid(), Guid.NewGuid(), category,
            "Make", "Model", "Plate", "White", 4, 2020);
        var scope = new FleetVehicleScope(vehicle.Id, vehicle.CaptainId, Guid.NewGuid(), category.Id,
            "pending", 1, 1, 1);
        var authority = new ScopedFleetVehicleReaderTests.ScopeSource { Page = [scope], Current = scope };
        var actor = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "control", ["cap-02.listVehicles"]);
        var filter = new FleetVehicleFilter(scope.CityId, category.Id, "pending");
        await using var db = Open(connection);
        await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
        db.AddRange(category, vehicle);
        await db.SaveChangesAsync(ct);
        try
        {
            var service = new ScopedFleetVehicleReader(new EfFleetCatalogStore(db), authority);
            Assert.Equal(vehicle.Id, Assert.Single((await service.ListAsync(actor, filter, null, 25, ct)).Items).Id);
            await using (var writer = Open(connection))
            {
                var current = await new EfFleetCatalogStore(writer).VehicleByIdAsync(vehicle.Id, ct);
                Assert.NotNull(current);
                current.Update(1, category, "Make", "Model", "Updated", "White", 4, 2020);
                await writer.SaveChangesAsync(ct);
            }
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                service.ListAsync(actor, filter, null, 25, ct))).Status);
            var revised = scope with { VehicleVersion = 2, DetailsVersion = 2 };
            authority.Page = [revised];
            authority.Current = revised;
            var result = Assert.Single((await service.ListAsync(actor, filter, null, 25, ct)).Items);
            Assert.Equal("Updated", result.Plate);
            Assert.Equal(2L, result.Version);
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(connection);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    [PostgresFact]
    public async Task CaptainCanClearHomewardAfterEligibilityRevocation()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        var connection = cs.ConnectionString;
        var captain = Guid.NewGuid();
        var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var vehicle = new RegisteredVehicle(Guid.NewGuid(), captain, category, "Make", "Model", "Plate", "White", 4, 2020);
        vehicle.Review(1, true, category, true);
        var approval = new TestApprovalAuthority(captain)
        {
            Approved = true, VerifiedVehicle = vehicle.Id, VerifiedDetailsVersion = 1
        };
        var clock = new TestClock { Now = Now };
        var actor = new AuthenticatedActor(captain, Guid.NewGuid(), "captain", []);
        var request = new HomewardMode(new GeoPoint(15.35, 44.2), Now.AddMinutes(10), true);
        var ct = CancellationToken.None;
        FleetDutyService Service(FleetContext db) => new(new EfFleetDutyStore(db),
            new CatalogEligibilitySource(new EfFleetCatalogStore(db), approval), new TestWork(db), clock);
        try
        {
            await using (var db = Open(connection))
            {
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
                db.AddRange(category, vehicle);
                await db.SaveChangesAsync(ct);
                await Service(db).SetAvailabilityAsync(actor, new Availability("online"), 1, ct);
            }
            await using (var db = Open(connection))
            {
                var enabled = await Service(db).SetHomewardAsync(actor, request, 2, ct);
                Assert.NotNull(enabled.Homeward);
                Assert.Equal(3L, enabled.Version);
            }
            approval.Approved = false;
            await using (var db = Open(connection))
            {
                var denied = await Assert.ThrowsAsync<AppFault>(() => Service(db).SetHomewardAsync(actor, request, 3, ct));
                Assert.Equal(403, denied.Status);
            }
            await using (var db = Open(connection))
            {
                var stale = await Assert.ThrowsAsync<AppFault>(() => Service(db).SetHomewardAsync(actor, request with { Enabled = false }, 2, ct));
                Assert.Equal(412, stale.Status);
            }
            await using (var db = Open(connection))
            {
                var cleared = await Service(db).SetHomewardAsync(actor, request with { Enabled = false }, 3, ct);
                Assert.Null(cleared.Homeward);
                Assert.Equal(4L, cleared.Version);
            }
            await using (var db = Open(connection))
            {
                var row = await db.Set<FleetDutyRecord>().SingleAsync(x => x.CaptainId == captain, ct);
                Assert.Null(row.HomeLatitude);
                Assert.Null(row.HomeLongitude);
                Assert.Null(row.HomeUntil);
                Assert.Equal(4L, row.Version);
            }
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(connection);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    [PostgresFact]
    public async Task ExpiredHomewardSweepClearsOnlyExpiredDestinationsAndIsRepeatable()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        var connection = cs.ConnectionString;
        var clock = new TestClock { Now = Now.AddMinutes(5) };
        var ct = CancellationToken.None;
        var expired = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var renewed = Guid.NewGuid();
        try
        {
            await using (var db = Open(connection))
            {
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
                foreach (var id in expired.Append(renewed))
                {
                    var duty = new CaptainDuty(id);
                    duty.GoOnline(1, true, new FleetVehicle(Guid.NewGuid(), id, Guid.NewGuid(), 4, VehicleApproval.Approved), Now);
                    duty.SetHomeward(2, new HomeDestination(15, 44, Now.AddMinutes(id == renewed ? 10 : 5)), Now);
                    db.Add(new FleetDutyRecord(duty));
                }
                await db.SaveChangesAsync(ct);
            }
            async Task<HomewardExpiryPage> Sweep(Guid? after, int limit)
            {
                await using var db = Open(connection);
                return await new FleetHomewardExpiryBatch(new EfFleetDutyStore(db), new TestWork(db), clock)
                    .RunAsync(after, limit, ct);
            }
            var services = new ServiceCollection();
            services.AddScoped(_ => Open(connection));
            services.AddScoped<IFleetDutyStore>(sp => new EfFleetDutyStore(sp.GetRequiredService<FleetContext>()));
            services.AddScoped<IUnitOfWork>(sp => new TestWork(sp.GetRequiredService<FleetContext>()));
            services.AddSingleton<TimeProvider>(clock);
            services.AddFleetHomewardExpiryMaintenance(new(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(30), 1));
            await using var provider = services.BuildServiceProvider();
            using var scheduler = new FleetHomewardExpiryScheduler(provider.GetRequiredService<IServiceScopeFactory>(),
                new(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(30), 1), clock,
                NullLogger<FleetHomewardExpiryScheduler>.Instance);
            var first = await scheduler.RunPageAsync(null, ct);
            Assert.Equal(1, first.Cleared);
            Assert.NotNull(first.NextCursor);
            var second = await scheduler.RunPageAsync(first.NextCursor, ct);
            Assert.Equal(new HomewardExpiryPage(1, 1, null), second);
            Assert.Equal(new HomewardExpiryPage(0, 0, null), await Sweep(null, 10));
            await using (var db = Open(connection))
            {
                var rows = await db.Set<FleetDutyRecord>().AsNoTracking().ToListAsync(ct);
                Assert.All(rows.Where(r => expired.Contains(r.CaptainId)), row =>
                {
                    Assert.Null(row.HomeLatitude);
                    Assert.Null(row.HomeLongitude);
                    Assert.Null(row.HomeUntil);
                    Assert.Equal(DutyState.Online, row.State);
                    Assert.Equal(4L, row.Version);
                });
                Assert.NotNull(Assert.Single(rows, r => r.CaptainId == renewed).HomeUntil);
            }
            clock.Now = Now.AddMinutes(10);
            // Deterministically interleave a genuine committed renewal after
            // discovery, but before the worker acquires the fleet lock.
            var renewedUntil = Now.AddMinutes(15);
            await using (var worker = Open(connection))
            {
                var work = new BeforeBeginWork(new TestWork(worker), async () =>
                {
                    await using var writer = Open(connection);
                    var store = new EfFleetDutyStore(writer);
                    await using var tx = await new TestWork(writer).BeginAsync(FleetTransaction.LockKey, ct);
                    var duty = await store.ReadAsync(renewed, ct);
                    var version = duty.Snapshot.Version;
                    duty.SetHomeward(version, new HomeDestination(16, 45, renewedUntil), clock.Now);
                    await store.StageAsync(duty, version, ct);
                    await tx.CommitAsync(ct);
                });
                var page = await new FleetHomewardExpiryBatch(new EfFleetDutyStore(worker), work, clock)
                    .RunAsync(null, 10, ct);
                Assert.Equal(new HomewardExpiryPage(1, 0, null), page);
            }
            await using (var db = Open(connection))
            {
                var row = await db.Set<FleetDutyRecord>().AsNoTracking().SingleAsync(r => r.CaptainId == renewed, ct);
                Assert.Equal(16d, row.HomeLatitude);
                Assert.Equal(45d, row.HomeLongitude);
                Assert.Equal(renewedUntil, row.HomeUntil);
                Assert.Equal(4L, row.Version);
            }
            clock.Now = renewedUntil;
            var concurrent = await Task.WhenAll(Sweep(null, 10), Sweep(null, 10));
            Assert.Equal(1, concurrent.Sum(p => p.Cleared));
            Assert.Equal(new HomewardExpiryPage(0, 0, null), await Sweep(null, 10));
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(connection);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    // Only the external CAP-01 approval authority is controlled for this integration
    // test. All catalog/duty data and transactions use PostgreSQL.
    [PostgresFact]
    public async Task VerifiedFleetCompositionRechecksExactReviewEvidenceAgainstPersistedDuty()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        var connection = cs.ConnectionString;
        var ct = CancellationToken.None;
        var captain = Guid.NewGuid();
        var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var vehicle = new RegisteredVehicle(Guid.NewGuid(), captain, category, "Make", "Model", "Plate", "White", 4, 2020);
        vehicle.Review(1, true, category, true);
        var clock = new TestClock { Now = Now };
        // Test-only review facts. Production CAP-01 must provide durable evidence.
        var review = new CaptainReviewEvidence(captain, true, true, Now.AddMinutes(1), 1);
        var documents = new VehicleReviewEvidence(captain, vehicle.Id, 2, true, Now.AddMinutes(10), 1);
        try
        {
            await using (var db = Open(connection))
            {
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
                var duty = new CaptainDuty(captain);
                duty.GoOnline(1, true, vehicle.Eligibility(category, true), Now);
                db.AddRange(category, vehicle, new FleetDutyRecord(duty));
                await db.SaveChangesAsync(ct);
            }
            var services = new ServiceCollection();
            services.AddScoped(_ => Open(connection));
            services.AddScoped<IFleetCatalogStore>(sp => new EfFleetCatalogStore(sp.GetRequiredService<FleetContext>()));
            services.AddScoped<IFleetDutyStore>(sp => new EfFleetDutyStore(sp.GetRequiredService<FleetContext>()));
            services.AddScoped<IUnitOfWork>(sp => new TestWork(sp.GetRequiredService<FleetContext>()));
            services.AddSingleton<TimeProvider>(clock);
            services.AddScoped<IFleetReviewEvidenceSource>(sp => new ExactReviewFacts(review, documents,
                sp.GetRequiredService<IFleetDutyStore>()));
            services.AddVerifiedFleetEligibility();
            await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            await using (var scope = provider.CreateAsyncScope())
            {
                var dispatch = scope.ServiceProvider.GetRequiredService<FleetDispatchService>();
                Assert.Empty((await dispatch.FindCandidatesWithEvidenceAsync(
                    scope.ServiceProvider.GetRequiredService<IUnitOfWork>(), category.Id, 4, null, 10, Limit, ct)).Candidates);
            }
            documents = documents with { DetailsVersion = 1 };
            FleetAssignmentEvidence evidence;
            await using (var scope = provider.CreateAsyncScope())
            {
                var dispatch = scope.ServiceProvider.GetRequiredService<FleetDispatchService>();
                var store = scope.ServiceProvider.GetRequiredService<IFleetDutyStore>();
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    dispatch.FindCandidatesAsync(category.Id, 4, null, 10, Limit, ct));
                var candidate = Assert.Single((await dispatch.FindCandidatesWithEvidenceAsync(
                    scope.ServiceProvider.GetRequiredService<IUnitOfWork>(), category.Id, 4, null, 10, Limit, ct)).Candidates);
                // Discovery returns only after the database transaction and lock are gone.
                Assert.Null(scope.ServiceProvider.GetRequiredService<FleetContext>().Database.CurrentTransaction);
                await Assert.ThrowsAsync<InvalidOperationException>(() => store.RequireDispatchTransactionAsync(ct));
                evidence = new FleetAssignmentEvidence(candidate.VehicleId, category.Version, candidate.DutyVersion);
                await using var tx = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync(FleetTransaction.LockKey, ct);
                Assert.Equal(DutyState.Busy, (await dispatch.StageAssignmentAsync(captain, Guid.NewGuid(), category.Id,
                    4, evidence, Limit, ct)).State);
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveAsync(ct);
                // Dispose without commit: caller retains transactional ownership.
            }
            clock.Now = Now.AddMinutes(1);
            await using (var scope = provider.CreateAsyncScope())
            {
                var dispatch = scope.ServiceProvider.GetRequiredService<FleetDispatchService>();
                Assert.Empty((await dispatch.FindCandidatesWithEvidenceAsync(
                    scope.ServiceProvider.GetRequiredService<IUnitOfWork>(), category.Id, 4, null, 10, Limit, ct)).Candidates);
                await using var tx = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync(FleetTransaction.LockKey, ct);
                var denied = await Assert.ThrowsAsync<AppFault>(() => dispatch.StageAssignmentAsync(captain, Guid.NewGuid(),
                    category.Id, 4, evidence, Limit, ct));
                Assert.Equal(409, denied.Status);
                Assert.True(await dispatch.StageEligibilityRevocationAsync(captain, ct));
                await tx.CommitAsync(ct);
            }
            await using (var db = Open(connection))
            {
                var duty = (await new EfFleetDutyStore(db).ReadAsync(captain, ct)).Snapshot;
                Assert.Equal(DutyState.Offline, duty.State);
                Assert.Equal(3L, duty.Version);
                Assert.Null(duty.AssignedTrip);
                Assert.Null(duty.VehicleId);
            }
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(connection);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    [PostgresFact]
    public async Task ReconciliationSweepsIdleDutyOnlyAndPreservesActiveTrip()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        var connection = cs.ConnectionString;
        var ct = CancellationToken.None;
        var eligible = Guid.NewGuid();
        var online = Guid.NewGuid();
        var resting = Guid.NewGuid();
        var busy = Guid.NewGuid();
        var trip = Guid.NewGuid();
        var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        var approval = new TestApprovalAuthority(eligible) { Approved = true, VerifiedDetailsVersion = 1 };
        var clock = new TestClock { Now = Now };
        try
        {
            await using (var db = Open(connection))
            {
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
                db.Add(category);
                foreach (var id in new[] { eligible, online, resting, busy })
                {
                    var registered = new RegisteredVehicle(Guid.NewGuid(), id, category,
                        "Make", "Model", id.ToString("N")[..12], "White", 4, 2020);
                    registered.Review(1, true, category, true);
                    if (id == eligible) approval.VerifiedVehicle = registered.Id;
                    var vehicle = registered.Eligibility(category, true);
                    var duty = new CaptainDuty(id);
                    duty.GoOnline(1, true, vehicle, Now);
                    if (id == resting) duty.StartBreak(2, Now, Now.AddMinutes(5), BreakResume.Manual);
                    if (id == busy) duty.Assign(2, trip, true, vehicle, category.Id, 4, Now, Limit);
                    db.AddRange(registered, new FleetDutyRecord(duty));
                }
                await db.SaveChangesAsync(ct);
            }
            var services = new ServiceCollection();
            services.AddScoped(_ => Open(connection));
            services.AddScoped<IFleetDutyStore>(sp => new EfFleetDutyStore(sp.GetRequiredService<FleetContext>()));
            services.AddScoped<IFleetCatalogStore>(sp => new EfFleetCatalogStore(sp.GetRequiredService<FleetContext>()));
            services.AddScoped<IUnitOfWork>(sp => new TestWork(sp.GetRequiredService<FleetContext>()));
            services.AddScoped<IFleetEligibilitySource>(sp => new CatalogEligibilitySource(
                sp.GetRequiredService<IFleetCatalogStore>(), approval));
            services.AddScoped<FleetDispatchService>();
            services.AddSingleton<TimeProvider>(clock);
            var schedule = new FleetEligibilityReconciliationSchedule(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(30), 1);
            services.AddFleetEligibilityMaintenance(schedule);
            var descriptors = services.ToArray();
            Assert.Throws<InvalidOperationException>(() => services.AddFleetEligibilityMaintenance(schedule));
            Assert.Equal(descriptors, services.ToArray());
            await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            using var scheduler = new FleetEligibilityReconciliationScheduler(
                provider.GetRequiredService<IServiceScopeFactory>(), schedule, clock,
                NullLogger<FleetEligibilityReconciliationScheduler>.Instance);
            async Task<EligibilityReconciliationPage> Sweep(Guid? after, int limit)
            {
                if (limit == 1) return await scheduler.RunPageAsync(after, ct);
                await using var scope = provider.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<FleetEligibilityReconciliationBatch>()
                    .RunAsync(after, limit, ct);
            }
            Guid? cursor = null;
            var scanned = 0;
            var reconciled = 0;
            do
            {
                var page = await Sweep(cursor, 1);
                scanned += page.Scanned;
                reconciled += page.Reconciled;
                cursor = page.NextCursor;
                Assert.InRange(scanned, 1, 3);
            } while (cursor != null);
            Assert.Equal(3, scanned);
            Assert.Equal(2, reconciled);
            Assert.Equal(new EligibilityReconciliationPage(1, 0, null), await Sweep(null, 10));
            await using (var db = Open(connection))
            {
                var store = new EfFleetDutyStore(db);
                Assert.Equal(DutyState.Online, (await store.ReadAsync(eligible, ct)).Snapshot.State);
                Assert.Equal(DutyState.Offline, (await store.ReadAsync(online, ct)).Snapshot.State);
                Assert.Equal(DutyState.Offline, (await store.ReadAsync(resting, ct)).Snapshot.State);
                var active = (await store.ReadAsync(busy, ct)).Snapshot;
                Assert.Equal(DutyState.Busy, active.State);
                Assert.Equal(trip, active.AssignedTrip);
                Assert.Equal(3L, active.Version);
            }

            // The eligible captain is discovered as idle. A separate committed
            // assignment wins the fleet lock before reconciliation begins.
            var newTrip = Guid.NewGuid();
            await using (var worker = Open(connection))
            {
                var store = new EfFleetDutyStore(worker);
                var catalog = new EfFleetCatalogStore(worker);
                var dispatch = new FleetDispatchService(catalog, store, new CatalogEligibilitySource(catalog, approval), clock);
                var work = new BeforeBeginWork(new TestWork(worker), async () =>
                {
                    await using var writer = Open(connection);
                    var writerStore = new EfFleetDutyStore(writer);
                    var writerCatalog = new EfFleetCatalogStore(writer);
                    var writerDispatch = new FleetDispatchService(writerCatalog, writerStore,
                        new CatalogEligibilitySource(writerCatalog, approval), clock);
                    await using var tx = await new TestWork(writer).BeginAsync(FleetTransaction.LockKey, ct);
                    var evidence = new FleetAssignmentEvidence(approval.VerifiedVehicle, category.Version, 2);
                    await writerDispatch.StageAssignmentAsync(eligible, newTrip, category.Id, 4, evidence, Limit, ct);
                    await tx.CommitAsync(ct);
                    approval.Approved = false;
                });
                var page = await new FleetEligibilityReconciliationBatch(store, dispatch, work).RunAsync(null, 10, ct);
                Assert.Equal(new EligibilityReconciliationPage(1, 0, null), page);
            }
            await using (var db = Open(connection))
            {
                var active = (await new EfFleetDutyStore(db).ReadAsync(eligible, ct)).Snapshot;
                Assert.Equal(DutyState.Busy, active.State);
                Assert.Equal(newTrip, active.AssignedTrip);
                Assert.Equal(3L, active.Version);
            }
            Assert.Equal(new EligibilityReconciliationPage(0, 0, null), await Sweep(null, 10));
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(connection);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    private sealed class ExactReviewFacts(CaptainReviewEvidence review, VehicleReviewEvidence documents,
        IFleetDutyStore duties) : IFleetReviewEvidenceSource
    {
        public async Task<CaptainReviewEvidence?> CaptainAsync(Guid captainId, CancellationToken ct)
        {
            await duties.RequireDispatchTransactionAsync(ct);
            return captainId == review.CaptainId ? review : null;
        }
        public async Task<VehicleReviewEvidence?> VehicleAsync(Guid captainId, Guid vehicleId, CancellationToken ct)
        {
            await duties.RequireDispatchTransactionAsync(ct);
            return captainId == documents.CaptainId && vehicleId == documents.VehicleId ? documents : null;
        }
    }

    private sealed class TestCategoryAuthority(Guid actorId, Guid categoryId) : IFleetCategoryAdministrationAuthority
    {
        public bool Allow { get; set; } = true;
        public int Authorized { get; private set; }
        public FleetCategoryChange? Change { get; private set; }
        public Task<bool> CanAccessAsync(AuthenticatedActor actor, Guid id, CancellationToken ct) =>
            Task.FromResult(actor.Id == actorId && id == categoryId);
        public Task<bool> AuthorizeAndStageAuditAsync(AuthenticatedActor actor, FleetCategoryChange change, CancellationToken ct)
        {
            if (!Allow || actor.Id != actorId || change.CategoryId != categoryId) return Task.FromResult(false);
            Authorized++;
            Change = change;
            return Task.FromResult(true);
        }
    }

    private sealed class TestApprovalAuthority(Guid captain) : IFleetApprovalAuthority
    {
        public bool Approved { get; set; }
        public Guid VerifiedVehicle { get; set; }
        public long VerifiedDetailsVersion { get; set; }
        public Task<bool> CaptainApprovedAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(id == captain && Approved);
        public Action? OnVerify { get; set; }
        public Task<bool> VehicleDocumentsVerifiedAsync(Guid id, Guid vehicle, long version, CancellationToken ct)
        {
            OnVerify?.Invoke();
            return Task.FromResult(id == captain && vehicle == VerifiedVehicle && version == VerifiedDetailsVersion);
        }
    }

    // Interleave the independent writer at the transaction boundary without
    // sleeping or relying on scheduler timing. Actual storage and locks remain real.
    private sealed class BeforeBeginWork(IUnitOfWork inner, Func<Task> before) : IUnitOfWork
    {
        public async Task<IWorkTransaction> BeginAsync(string lockKey, CancellationToken ct)
        {
            await before();
            return await inner.BeginAsync(lockKey, ct);
        }
        public Task SaveAsync(CancellationToken ct) => inner.SaveAsync(ct);
    }

    private sealed class TestWork(FleetContext db) : IUnitOfWork
    {
        public async Task<IWorkTransaction> BeginAsync(string lockKey, CancellationToken ct)
        {
            var transaction = await db.Database.BeginTransactionAsync(ct);
            try
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
                return new Transaction(db, transaction);
            }
            catch { await transaction.DisposeAsync(); throw; }
        }
        public async Task SaveAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);
        private sealed class Transaction(FleetContext db, IDbContextTransaction transaction) : IWorkTransaction
        {
            public async Task CommitAsync(CancellationToken ct)
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            public ValueTask DisposeAsync() => transaction.DisposeAsync();
        }
    }

    [Fact]
    public async Task NonCaptainCannotReachStorageOrEligibility()
    {
        // Role rejection must occur before any database connection is opened.
        var service = new FleetDutyService(null!, null!, null!, TimeProvider.System);
        foreach (var role in new[] { "rider", "control", "unknown", "captain" })
        {
            var actor = new AuthenticatedActor(Guid.NewGuid(), role == "captain" ? Guid.Empty : Guid.NewGuid(), role, []);
            var fault = await Assert.ThrowsAsync<AppFault>(() =>
                service.SetAvailabilityAsync(actor, new Availability("online"), 1, CancellationToken.None));
            Assert.Equal(403, fault.Status);
            fault = await Assert.ThrowsAsync<AppFault>(() =>
                service.SetHomewardAsync(actor, new HomewardMode(new GeoPoint(15, 44), Now, true), 1, CancellationToken.None));
            Assert.Equal(403, fault.Status);
        }
    }
}
