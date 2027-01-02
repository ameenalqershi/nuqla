using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Application.Fleet;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Dispatch;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests;

public sealed class SerialSchemaMigrationTests
{
    private const string Previous = "20261213054144_ReportingStorage";
    private static readonly DateTimeOffset Now = new(2026,12,14,1,0,0,TimeSpan.Zero);
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = Now;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    [Fact]
    public void CaptainSchemaIsExplicitAndSnapshotMatches()
    {
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, "Host=localhost;Database=nuqla_test;Username=test");
        using var db = new NuqlaDbContext(options.Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, x => x.EndsWith("_CaptainOnboardingStorage", StringComparison.Ordinal));
        Assert.True(index > 0);
        Assert.Equal(Previous, migrations[index - 1]);
        Assert.Equal(new[] {"document_file_views","document_reviews","registrations","review_decisions","review_revisions","vehicle_decisions"},
            db.Model.GetEntityTypes().Where(x => x.GetSchema() == "captain_onboarding")
                .Select(x => x.GetTableName()).Order().ToArray());
    }

    [PostgresFact]
    public async Task CaptainSchemaUpgradeRollbackAndReupgradePreserveHistoricalRows()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var pg = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", pg.Database ?? "", StringComparison.Ordinal);
        pg.Database = "nuqla_serial_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, pg.ConnectionString);
        await using var db = new NuqlaDbContext(options.Options);
        var created = false;
        try
        {
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await db.GetService<IMigrator>().MigrateAsync(Previous);
            var captain = new UserAccount(Guid.NewGuid(), "+967700000001", "captain", Now);
            var rider = new UserAccount(Guid.NewGuid(), "+967700000002", "rider", Now);
            var reviewer = new UserAccount(Guid.NewGuid(), "admin:serial-review", "control", Now);
            var session = new LoginSession(Guid.NewGuid(), rider.Id, Guid.NewGuid(),
                new string('a',64), new string('b',64), Now);
            var category = new FleetCategory(Guid.NewGuid(), "Preserved category", 4, true, null);
            var vehicle = new RegisteredVehicle(Guid.NewGuid(), captain.Id, category, "Make", "Model", "Plate", "White", 4, 2020);
            var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), category.Id, 1, 100, 200, 30, 100, 0, 10000, 500, Now.AddDays(-1), true);
            var quote = FareCalculator.Issue(rider.Id, Guid.NewGuid(), Guid.NewGuid(), tariff.ZoneId,
                category.Id, 1, 1000, 60, false, tariff, Now, TimeSpan.FromMinutes(5));
            var ticket = new SupportTicket(rider.Id, TicketRequesterRole.Rider, "Preserved ticket", "general", "prior", Now);
            var export = new ReportExport(reviewer.Id, new("trips", Now.AddDays(-1), Now), "csv");
            db.AddRange(captain, rider, reviewer, session, category, vehicle, tariff, quote);
            await db.SaveChangesAsync();
            await Support.HistoricalTicket.InsertAsync(db, ticket);
            // The export row is written in the historical shape: ready_at came later (#117).
            var selection = System.Text.Json.JsonSerializer.Serialize(export.Selection);
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO reporting.exports (id, owner_id, format, status, selection) VALUES ({export.Id}, {reviewer.Id}, 'csv', 'Queued', {selection}::jsonb)");

            // Capture every existing application table, including empty tables,
            // by a deterministic JSON representation. Migration history and
            // new module schemas are deliberately outside the comparison.
            var before = await Snapshot(pg.ConnectionString);
            await DatabaseMigrator.MigrateAsync(db);
            await DatabaseMigrator.MigrateAsync(db);
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.Equal(db.Database.GetMigrations().ToArray(), (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            Assert.Equal(before, await Snapshot(pg.ConnectionString));

            var clock = new Clock();
            var policy = new DocumentRequirements(Guid.NewGuid(), 1, ["id"], ["vehicle"]);
            var store = new CaptainReviewStore(db, policy, clock);
            var identityDoc = Guid.NewGuid();
            var vehicleDoc = Guid.NewGuid();
            var audit = Guid.NewGuid();
            db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.CaptainAsync(captain.Id, default));
            await using (var tx = await Begin(db))
            {
                Assert.Null(await store.CaptainAsync(captain.Id, default));
                await store.StageSubmissionAsync(new DocumentReview(identityDoc, captain.Id, null, null, "id",
                    Guid.NewGuid(), Now, Now.AddHours(1)), default);
                await db.SaveChangesAsync();
                await store.StageDecisionAsync(captain.Id, identityDoc, 1, true, false, reviewer.Id, audit, null, default);
                await db.SaveChangesAsync();
                await store.StageSubmissionAsync(new DocumentReview(vehicleDoc, captain.Id, vehicle.Id, 1, "vehicle",
                    Guid.NewGuid(), Now, Now.AddMinutes(30)), default);
                await db.SaveChangesAsync();
                await store.StageDecisionAsync(captain.Id, vehicleDoc, 1, true, false, reviewer.Id, Guid.NewGuid(), null, default);
                await db.SaveChangesAsync();
                var evidence = (await store.CaptainAsync(captain.Id, default))!;
                Assert.False(evidence.Approved);
                await store.StageCaptainApprovalAsync(captain.Id, evidence.ReviewVersion, reviewer.Id, Guid.NewGuid(), default);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            db.ChangeTracker.Clear();
            await using (var tx = await Begin(db))
            {
                var authority = new ReviewedFleetApprovalAuthority(store, clock);
                Assert.True(await authority.CaptainApprovedAsync(captain.Id, default));
                Assert.True(await authority.VehicleDocumentsVerifiedAsync(captain.Id, vehicle.Id, 1, default));
                Assert.False(await authority.VehicleDocumentsVerifiedAsync(captain.Id, vehicle.Id, 2, default));
                clock.Current = Now.AddMinutes(30);
                Assert.False(await authority.VehicleDocumentsVerifiedAsync(captain.Id, vehicle.Id, 1, default));
                clock.Current = Now;
                await store.StageDecisionAsync(captain.Id, identityDoc, 2, false, true, reviewer.Id, Guid.NewGuid(), "revoked", default);
                await db.SaveChangesAsync();
                Assert.False(await authority.CaptainApprovedAsync(captain.Id, default));
                await tx.RollbackAsync();
            }
            db.ChangeTracker.Clear();
            await using (var tx = await Begin(db))
            {
                Assert.True((await store.CaptainAsync(captain.Id, default))!.Approved);
                Assert.NotNull(await db.Set<ReviewDecisionRecord>().FindAsync(audit));
                Assert.Equal(3, await db.Set<ReviewDecisionRecord>().CountAsync());
                await tx.CommitAsync();
            }
            var invalid = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE captain_onboarding.review_revisions SET \"Version\" = 0 WHERE \"CaptainId\" = {captain.Id}"));
            Assert.Equal(PostgresErrorCodes.CheckViolation, invalid.SqlState);
            Assert.Equal(before, await Snapshot(pg.ConnectionString));
            await db.GetService<IMigrator>().MigrateAsync(Previous);
            var history = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            Assert.Equal(Previous, history.Last());
            Assert.Equal(db.Database.GetMigrations().Take(history.Length).ToArray(), history);
            Assert.DoesNotContain(history, m => m.EndsWith("_CaptainOnboardingStorage", StringComparison.Ordinal));
            Assert.Equal(before, await Snapshot(pg.ConnectionString));
            await DatabaseMigrator.MigrateAsync(db);
            Assert.Equal(db.Database.GetMigrations().ToArray(), (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            Assert.Equal(before, await Snapshot(pg.ConnectionString));
            db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<DocumentReview>().ToListAsync());
            Assert.Empty(await db.Set<ReviewDecisionRecord>().ToListAsync());
            var kept = await db.Set<ReportExport>().AsNoTracking().SingleAsync(x => x.Id == export.Id);
            Assert.Equal((null, null), (kept.ReadyAt, kept.CityId));
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        }
        finally
        {
            if (created) await db.Database.EnsureDeletedAsync();
        }
    }

    [PostgresFact]
    public async Task ScopedAuthorizationUpgradePreservesHistoryAndEnforcesLiveRevocation()
    {
        const string previous = "20261214022716_CaptainOnboardingStorage";
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var pg = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", pg.Database ?? "", StringComparison.Ordinal);
        pg.Database = "nuqla_scope_serial_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, pg.ConnectionString);
        await using var db = new NuqlaDbContext(options.Options);
        var created = false;
        try
        {
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await db.GetService<IMigrator>().MigrateAsync(previous);
            const string permission = "cap-01.reviewCaptain";
            var account = new UserAccount(Guid.NewGuid(), "admin:scope-serial", "control", Now);
            account.SetPermissions([permission]);
            var session = new LoginSession(Guid.NewGuid(), account.Id, Guid.NewGuid(),
                new string('c', 64), new string('d', 64), Now);
            db.AddRange(account, session);
            await db.SaveChangesAsync();
            var before = await Snapshot(pg.ConnectionString, ["authorization", "trips", "dispatch"]);
            var priorHistory = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            await DatabaseMigrator.MigrateAsync(db);
            await DatabaseMigrator.MigrateAsync(db);
            Assert.False(db.Database.HasPendingModelChanges());
            var history = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            Assert.Equal(priorHistory, history.Take(priorHistory.Length));
            Assert.EndsWith("_ResourceAuthorizationStorage", history[priorHistory.Length]);
            Assert.Equal(db.Database.GetMigrations().ToArray(), history);
            Assert.Equal(before, await Snapshot(pg.ConnectionString, ["authorization", "trips", "dispatch"]));
            Assert.Empty(await db.Set<DocumentFileView>().ToListAsync());
            Assert.Empty(await db.Set<Nuqla.Domain.Support.PushDevice>().ToListAsync());
            Assert.Empty(await db.Set<Nuqla.Domain.CaptainOnboarding.CaptainRegistrationRecord>().ToListAsync());
            Assert.Empty(await db.Set<Nuqla.Domain.CaptainOnboarding.VehicleDecisionRecord>().ToListAsync());
            Assert.Empty(await db.Set<StaffRoleRecord>().ToListAsync());
            Assert.Empty(await db.Set<StaffAssignment>().ToListAsync());
            Assert.Empty(await db.Set<AuditEntry>().ToListAsync());

            var issuer = Guid.NewGuid();
            var resource = Guid.NewGuid();
            var grant = new ResourceGrant(account.Id, permission, "captain", resource, issuer, Now);
            db.Add(grant);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var actor = new AuthenticatedActor(account.Id, session.Id, "control", [permission]);
            var authority = new PostgresResourceAuthorization(db, new Clock());
            await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted))
            {
                Assert.Equal(1L, await authority.RequireAsync(actor, permission, "captain", resource, default));
                var denied = await Assert.ThrowsAsync<AppFault>(() =>
                    authority.RequireAsync(actor, permission, "captain", Guid.NewGuid(), default));
                Assert.Equal(403, denied.Status);
                await tx.CommitAsync();
            }
            var stored = await db.Set<ResourceGrant>().SingleAsync();
            stored.Revoke(issuer, 1, Now.AddSeconds(1));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted))
            {
                var denied = await Assert.ThrowsAsync<AppFault>(() =>
                    authority.RequireAsync(actor, permission, "captain", resource, default));
                Assert.Equal(403, denied.Status);
            }
            var invalid = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
                "UPDATE \"authorization\".resource_grants SET \"Version\" = 0"));
            Assert.Equal(PostgresErrorCodes.CheckViolation, invalid.SqlState);
            Assert.Equal(before, await Snapshot(pg.ConnectionString, ["authorization", "trips", "dispatch"]));
            await db.GetService<IMigrator>().MigrateAsync(previous);
            Assert.Equal(priorHistory, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            Assert.Equal(before, await Snapshot(pg.ConnectionString, ["authorization", "trips", "dispatch"]));
            await DatabaseMigrator.MigrateAsync(db);
            db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<ResourceGrant>().ToListAsync());
            Assert.Equal(history, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            Assert.Equal(before, await Snapshot(pg.ConnectionString, ["authorization", "trips", "dispatch"]));
        }
        finally
        {
            if (created) await db.Database.EnsureDeletedAsync();
        }
    }

    [PostgresFact]
    public async Task TripAndDispatchUpgradePreservesPriorRowsAndEnforcesAtomicAssignment()
    {
        const string previous = "20261215215713_ResourceAuthorizationStorage";
        const string tripMigration = "20261215222041_TripLifecycleStorage";
        const string dispatchMigration = "20261215222115_DispatchOfferStorage";
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var pg = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", pg.Database ?? "", StringComparison.Ordinal);
        pg.Database = "nuqla_trip_serial_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, pg.ConnectionString);
        await using var db = new NuqlaDbContext(options.Options);
        var created = false;
        try
        {
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(previous);
            var rider = new UserAccount(Guid.NewGuid(), "+967700000011", "rider", Now);
            var captain = new UserAccount(Guid.NewGuid(), "+967700000012", "captain", Now);
            var other = new UserAccount(Guid.NewGuid(), "+967700000013", "captain", Now);
            var reviewer = new UserAccount(Guid.NewGuid(), "admin:trip-serial", "control", Now);
            var category = new FleetCategory(Guid.NewGuid(), "Historical category", 4, true, null);
            var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), category.Id, 1, 100, 200, 30, 100, 0, 10000, 500, Now.AddDays(-1), true);
            var quote = FareCalculator.Issue(rider.Id, Guid.NewGuid(), Guid.NewGuid(), tariff.ZoneId,
                category.Id, 2, 1000, 60, false, tariff, Now, TimeSpan.FromMinutes(5));
            quote.BindRouteEvidence(new(tariff.ZoneId, 1, 10000, tariff.ZoneId, 1, 10000, category.Version,
                15.34, 44.21, 15.4, 44.3, Now));
            var tripId = Guid.NewGuid();
            quote.MarkConsumed(tripId, Now.AddSeconds(1));
            var grant = new ResourceGrant(reviewer.Id, "cap-01.reviewCaptain", "captain", captain.Id, Guid.NewGuid(), Now);
            db.AddRange(rider, captain, other, reviewer, category, tariff, quote, grant);
            await db.SaveChangesAsync();
            var oldRows = await Snapshot(pg.ConnectionString, ["trips", "dispatch"]);
            var oldHistory = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            await migrator.MigrateAsync(tripMigration);
            Assert.Equal(oldHistory.Append(tripMigration), await db.Database.GetAppliedMigrationsAsync());
            Assert.Equal(oldRows, await Snapshot(pg.ConnectionString, ["trips", "dispatch"]));
            var trip = TripLifecycle.CreateSearching(tripId, rider.Id, Guid.NewGuid(), quote);
            // Seed the exact historical schema, which does not yet have StartedAt.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO trips.trips ("Id","RiderId","QuoteId","PaymentMethodId","PickupId","DestinationId",
                    "PickupLatitude","PickupLongitude","DestinationLatitude","DestinationLongitude",
                    "ZoneId","CategoryId","CategoryVersion","Passengers","TariffId","TariffVersion",
                    "QuotedFareMinor","QuotedCommissionMinor","BookedAt","UpdatedAt","Status","Version")
                VALUES ({trip.Id},{trip.RiderId},{trip.QuoteId},{trip.PaymentMethodId},{trip.PickupId},{trip.DestinationId},
                    {trip.PickupLatitude},{trip.PickupLongitude},{trip.DestinationLatitude},{trip.DestinationLongitude},
                    {trip.ZoneId},{trip.CategoryId},{trip.CategoryVersion},{trip.Passengers},{trip.TariffId},{trip.TariffVersion},
                    {trip.QuotedFareMinor},{trip.QuotedCommissionMinor},{trip.BookedAt},{trip.UpdatedAt},{trip.Status.ToString()},{trip.Version})
                """);
            db.ChangeTracker.Clear();
            var withTrip = await Snapshot(pg.ConnectionString, ["dispatch"], historicalTripShape: true);
            await migrator.MigrateAsync(dispatchMigration);
            Assert.Equal(oldHistory.Append(tripMigration).Append(dispatchMigration), await db.Database.GetAppliedMigrationsAsync());
            Assert.Equal(withTrip, await Snapshot(pg.ConnectionString, ["dispatch"], historicalTripShape: true));
            await DatabaseMigrator.MigrateAsync(db);
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.False(db.Database.HasPendingModelChanges());
            var startMigration = Assert.Single(db.Database.GetMigrations(),
                m => m.EndsWith("_TripStartVerificationStorage", StringComparison.Ordinal));
            var completionMigration = Assert.Single(db.Database.GetMigrations(),
                m => m.EndsWith("_TripCompletionStorage", StringComparison.Ordinal));
            var walletMigration = Assert.Single(db.Database.GetMigrations(),
                m => m.EndsWith("_WalletLedgerStorage", StringComparison.Ordinal));
            var paymentMigration = Assert.Single(db.Database.GetMigrations(),
                m => m.EndsWith("_PaymentEvidenceStorage", StringComparison.Ordinal));
            var financeMigration = Assert.Single(db.Database.GetMigrations(),
                m => m.EndsWith("_FinancePayablesStorage", StringComparison.Ordinal));
            var cashMigration = Assert.Single(db.Database.GetMigrations(),
                m => m.EndsWith("_TripCashConfirmationStorage", StringComparison.Ordinal));
            var presentationMigration = Assert.Single(db.Database.GetMigrations(),
                m => m.EndsWith("_FareQuotePresentationStorage", StringComparison.Ordinal));
            var dutyHistoryMigration = Assert.Single(db.Database.GetMigrations(),
                m => m.EndsWith("_FleetDutyHistoryStorage", StringComparison.Ordinal));
            var cancellationMigration=Assert.Single(db.Database.GetMigrations(),
                m=>m.EndsWith("_TripCancellationStorage",StringComparison.Ordinal));
            var metricsMigration=Assert.Single(db.Database.GetMigrations(),
                m=>m.EndsWith("_DispatchPickupMetricsStorage",StringComparison.Ordinal));
            var meterMigration=Assert.Single(db.Database.GetMigrations(),
                m=>m.EndsWith("_TripMeterStorage",StringComparison.Ordinal));
            var settlementMigration=Assert.Single(db.Database.GetMigrations(),
                m=>m.EndsWith("_CashSettlementDraftStorage",StringComparison.Ordinal));
            var approvalMigration=Assert.Single(db.Database.GetMigrations(),
                m=>m.EndsWith("_CashSettlementApprovalStorage",StringComparison.Ordinal));
            var captainProjectionMigration=Assert.Single(db.Database.GetMigrations(),
                m=>m.EndsWith("_CaptainProjectionStampStorage",StringComparison.Ordinal));
            var assignmentPresentationMigration=Assert.Single(db.Database.GetMigrations(),
                m=>m.EndsWith("_TripAssignmentPresentationStorage",StringComparison.Ordinal));
            var staffMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_StaffAccessStorage",StringComparison.Ordinal));
            var suspensionMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_AccountSuspensionPeriod",StringComparison.Ordinal));
            var safetyMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_SafetyStorage",StringComparison.Ordinal));
            var privacyMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_AccountPrivacyStorage",StringComparison.Ordinal));
            var rulesMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_DispatchRuleStorage",StringComparison.Ordinal));
            var securityMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_StaffSecurityStorage",StringComparison.Ordinal));
            var remittanceMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_CashRemittanceStorage",StringComparison.Ordinal));
            var zoneMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_ZoneChangeStorage",StringComparison.Ordinal));
            var electronicMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_ElectronicMoneyStorage",StringComparison.Ordinal));
            var administrationMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_AdministrationStorage",StringComparison.Ordinal));
            var personalOfferMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_PersonalOfferStorage",StringComparison.Ordinal));
            var meterFallbackMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_TripMeterFallback",StringComparison.Ordinal));
            var promotionCityMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_PromotionCity",StringComparison.Ordinal));
            var permissionsMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_RemoveUnservedPermissions",StringComparison.Ordinal));
            var readyMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_ReportExportReadyAt",StringComparison.Ordinal));
            var missedMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_MissedRecipients",StringComparison.Ordinal));
            var fixDigestMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_TripMeterFixDigest",StringComparison.Ordinal));
            var storedTimeMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_StoredTimeRules",StringComparison.Ordinal));
            var replyRetentionMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_ReplyRetentionAndShareOrder",StringComparison.Ordinal));
            var exportCityMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_ReportExportCity",StringComparison.Ordinal));
            var dutyChangeMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_DutyChangedVersion",StringComparison.Ordinal));
            var expenseMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_CaptainExpenseStorage",StringComparison.Ordinal));
            var discountMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_CouponDiscountStorage",StringComparison.Ordinal));
            var proposalMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_ChangeProposalStorage",StringComparison.Ordinal));
            var registrationMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_CaptainRegistrationStorage",StringComparison.Ordinal));
            var pushDeviceMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_PushDeviceStorage",StringComparison.Ordinal));
            var documentFileMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_CaptainDocumentFileStorage",StringComparison.Ordinal));
            var releaseMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_AssignmentReleaseHistory",StringComparison.Ordinal));
            var noShowMigration=Assert.Single(db.Database.GetMigrations(),m=>m.EndsWith("_ReportedNoShowStorage",StringComparison.Ordinal));
            var ratingMigration=Assert.Single(db.Database.GetMigrations(),
                m=>m.EndsWith("_TripParticipantRatingStorage",StringComparison.Ordinal));
            Assert.Equal(oldHistory.Append(tripMigration).Append(dispatchMigration).Append(startMigration).Append(completionMigration).Append(walletMigration).Append(paymentMigration).Append(financeMigration).Append(cashMigration).Append(presentationMigration).Append(dutyHistoryMigration).Append(cancellationMigration).Append(metricsMigration).Append(meterMigration).Append(settlementMigration).Append(approvalMigration).Append(captainProjectionMigration).Append(assignmentPresentationMigration).Append(ratingMigration).Append(noShowMigration).Append(releaseMigration).Append(documentFileMigration).Append(pushDeviceMigration).Append(registrationMigration).Append(staffMigration).Append(suspensionMigration).Append(proposalMigration).Append(safetyMigration).Append(privacyMigration).Append(rulesMigration).Append(securityMigration).Append(remittanceMigration).Append(discountMigration).Append(expenseMigration).Append(zoneMigration).Append(electronicMigration).Append(administrationMigration).Append(personalOfferMigration).Append(meterFallbackMigration).Append(promotionCityMigration).Append(permissionsMigration).Append(readyMigration).Append(missedMigration).Append(dutyChangeMigration).Append(fixDigestMigration).Append(exportCityMigration).Append(storedTimeMigration).Append(replyRetentionMigration),
                await db.Database.GetAppliedMigrationsAsync());
            Assert.Empty(await db.Set<Nuqla.Domain.Finance.CashSettlementDraft>().AsNoTracking().ToListAsync());
            Assert.Empty(await db.Set<Nuqla.Domain.Finance.CashSettlementLine>().AsNoTracking().ToListAsync());
            Assert.Empty(await db.Set<TripMeter>().AsNoTracking().ToListAsync());
            Assert.Empty(await db.Set<TripCancellationQuote>().AsNoTracking().ToListAsync());
            Assert.Empty(await db.Set<FareQuotePresentation>().AsNoTracking().ToListAsync());
            Assert.Empty(await db.Set<Nuqla.Domain.Finance.CaptainEarning>().AsNoTracking().ToListAsync());
            Assert.Empty(await db.Set<Nuqla.Domain.Finance.CaptainWithdrawal>().AsNoTracking().ToListAsync());
            Assert.Empty(await db.Set<Nuqla.Domain.Finance.WithdrawalAudit>().AsNoTracking().ToListAsync());
            Assert.Empty(await db.Set<Nuqla.Domain.Payments.PaymentOperation>().AsNoTracking().ToListAsync());
            Assert.Empty(await db.Set<Nuqla.Domain.Payments.PaymentEventReceipt>().AsNoTracking().ToListAsync());
            Assert.Empty(await db.Set<Nuqla.Domain.Wallets.WalletPosting>().AsNoTracking().ToListAsync());
            var upgraded = await db.Set<TripLifecycle>().AsNoTracking().SingleAsync();
            Assert.Null(upgraded.CompletedAt);
            Assert.Null(upgraded.CashConfirmedAt);
            Assert.Null(upgraded.CancelledAt);
            Assert.Null(upgraded.CancellationQuoteId);
            Assert.Null(upgraded.CancellationReasonCode);
            Assert.Null(upgraded.CashConfirmationKeyHash);
            Assert.Null(upgraded.CashConfirmationRequestVersion);
            Assert.Null(upgraded.FinalFareMinor);
            Assert.Null(upgraded.CompletionEvidenceId);
            Assert.Null((await db.Set<TripLifecycle>().AsNoTracking().SingleAsync()).StartedAt);
            Assert.Empty(await db.Set<TripStartChallenge>().AsNoTracking().ToListAsync());
            Assert.Equal(withTrip, await Snapshot(pg.ConnectionString, ["dispatch"], historicalTripShape: true));
            var a = new DispatchOffer(Guid.NewGuid(), tripId, rider.Id, captain.Id, Guid.NewGuid(), category.Id,
                1, category.Version, 1, 2, trip.PickupPoint, Now.AddSeconds(1), Now.AddMinutes(1));
            var b = new DispatchOffer(Guid.NewGuid(), tripId, rider.Id, other.Id, Guid.NewGuid(), category.Id,
                1, category.Version, 1, 2, trip.PickupPoint, Now.AddSeconds(1), Now.AddMinutes(1));
            db.AddRange(a, b);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var at = Now.AddSeconds(2);
            await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted))
            {
                var loadedTrip = await db.Set<TripLifecycle>().SingleAsync(x => x.Id == tripId);
                var loadedOffer = await db.Set<DispatchOffer>().SingleAsync(x => x.Id == a.Id);
                loadedTrip.Assign(1, captain.Id, a.Id, at);
                loadedOffer.Accept(captain.Id, 1, loadedTrip.Version, at);
                await db.SaveChangesAsync();
                await tx.RollbackAsync();
            }
            db.ChangeTracker.Clear();
            Assert.Equal(TripLifecycleStatus.Searching, (await db.Set<TripLifecycle>().SingleAsync()).Status);
            Assert.All(await db.Set<DispatchOffer>().ToListAsync(), x => Assert.Equal(DispatchOfferState.Pending, x.State));
            db.ChangeTracker.Clear();
            await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted))
            {
                var loadedTrip = await db.Set<TripLifecycle>().SingleAsync();
                var loadedOffer = await db.Set<DispatchOffer>().SingleAsync(x => x.Id == a.Id);
                loadedTrip.Assign(1, captain.Id, a.Id, at);
                loadedOffer.Accept(captain.Id, 1, loadedTrip.Version, at);
                await db.SaveChangesAsync();
                var competitor = await db.Set<DispatchOffer>().SingleAsync(x => x.Id == b.Id);
                competitor.Accept(other.Id, 1, loadedTrip.Version, at);
                var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(duplicate.InnerException).SqlState);
                await tx.RollbackAsync();
            }
            db.ChangeTracker.Clear();
            var invalid = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE trips.trips SET \"Version\" = 0 WHERE \"Id\" = {tripId}"));
            Assert.Equal(PostgresErrorCodes.CheckViolation, invalid.SqlState);
            Assert.Equal(withTrip, await Snapshot(pg.ConnectionString, ["dispatch"], historicalTripShape: true));
            await migrator.MigrateAsync(startMigration);
            Assert.Equal(oldHistory.Append(tripMigration).Append(dispatchMigration).Append(startMigration), await db.Database.GetAppliedMigrationsAsync());
            Assert.Equal(withTrip, await Snapshot(pg.ConnectionString, ["dispatch"], historicalTripShape: true));
            await migrator.MigrateAsync(dispatchMigration);
            Assert.Equal(oldHistory.Append(tripMigration).Append(dispatchMigration), await db.Database.GetAppliedMigrationsAsync());
            Assert.Equal(withTrip, await Snapshot(pg.ConnectionString, ["dispatch"], historicalTripShape: true));
            await migrator.MigrateAsync(tripMigration);
            Assert.Equal(withTrip, await Snapshot(pg.ConnectionString, ["dispatch"], historicalTripShape: true));
            Assert.Equal(oldHistory.Append(tripMigration), await db.Database.GetAppliedMigrationsAsync());
            await migrator.MigrateAsync(previous);
            Assert.Equal(oldHistory, await db.Database.GetAppliedMigrationsAsync());
            Assert.Equal(oldRows, await Snapshot(pg.ConnectionString, ["trips", "dispatch"]));
            await DatabaseMigrator.MigrateAsync(db);
            db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<TripLifecycle>().ToListAsync());
            Assert.Empty(await db.Set<DispatchOffer>().ToListAsync());
            Assert.Equal(oldRows, await Snapshot(pg.ConnectionString, ["trips", "dispatch"]));
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        }
        finally
        {
            if (created) await db.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<IDbContextTransaction> Begin(NuqlaDbContext db)
    {
        var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({FleetTransaction.LockKey}, 0))");
            return tx;
        }
        catch { await tx.DisposeAsync(); throw; }
    }

    private static async Task<string[]> Snapshot(string cs, string[]? excludedSchemas = null, bool historicalTripShape = false)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        var tables = new List<(string Schema,string Name)>();
        await using (var command = new NpgsqlCommand("""
            SELECT schemaname, tablename FROM pg_tables
            WHERE schemaname NOT IN ('pg_catalog','information_schema','wallet','payments','finance','safety','administration')
              AND NOT (schemaname = ANY(@excluded))
              AND schemaname NOT LIKE 'pg_%'
              AND NOT (schemaname = 'foundation' AND tablename = '__ef_migrations')
              AND NOT (schemaname = 'pricing' AND tablename = 'fare_quote_presentation')
              AND NOT (schemaname = 'fleet' AND tablename IN ('duty_observations','captain_projection_stamps'))
              AND NOT (schemaname = 'captain_onboarding' AND tablename IN ('document_file_views','registrations','vehicle_decisions'))
              AND NOT (schemaname = 'support' AND tablename = 'push_devices')
              AND NOT (schemaname = 'dispatch' AND tablename = 'rules')
              AND NOT (schemaname = 'identity' AND tablename IN ('account_suspensions','account_challenges','account_deletions','staff_security'))
              AND NOT (schemaname = 'authorization' AND tablename IN ('staff_roles','staff_assignments','audit_entries','change_proposals'))
            ORDER BY schemaname, tablename
            """, conn))
        {
            command.Parameters.AddWithValue("excluded", excludedSchemas ?? ["captain_onboarding", "authorization", "trips", "dispatch"]);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) tables.Add((reader.GetString(0),reader.GetString(1)));
        }
        var rows = new List<string>();
        using var identifier = new NpgsqlCommandBuilder();
        foreach (var (schema,name) in tables)
        {
            if (historicalTripShape && schema == "trips" && (name == "start_challenges" || name == "cancellation_quotes" || name == "trip_meters" || name == "assignment_presentation" || name == "participant_ratings" || name == "assignment_releases")) continue;
            var table = identifier.QuoteIdentifier(schema) + "." + identifier.QuoteIdentifier(name);
            // ready_at (#117) and city_id (#199) were added after every historical baseline; a queued export keeps them null, asserted apart.
            var row = schema == "reporting" && name == "exports" ? "(to_jsonb(t) - ARRAY['ready_at','city_id'])" :
                // ChangedAt (#202) came later too and is asserted apart.
                schema == "support" && name == "tickets" ? "(to_jsonb(t) - 'ChangedAt')" :
                historicalTripShape && schema == "trips" && name == "trips"
                ? "(to_jsonb(t) - ARRAY['StartedAt','CompletedAt','CompletionEvidenceId','CompletionPolicyId','ActualDistanceMeters','ActualDurationSeconds','FinalPeakApplies','FinalFareMinor','FinalCommissionMinor','FareBasis','DiscountMinor','CashConfirmedAt','CashConfirmationKeyHash','CashConfirmationRequestVersion','CancellationQuoteId','CancellationReasonCode','CancelledAt','NoShowPolicyId','NoShowPolicyVersion','NoShowWaitSeconds','NoShowRadiusMeters','NoShowObservedAt','NoShowSequence','NoShowLatitude','NoShowLongitude','NoShowAccuracyMeters'])" : "to_jsonb(t)";
            await using var cmd = new NpgsqlCommand(
                $"SELECT COALESCE(jsonb_agg({row} ORDER BY {row}::text), '[]'::jsonb)::text FROM {table} t",conn);
            rows.Add(table + ":" + (string?)await cmd.ExecuteScalarAsync());
        }
        return rows.ToArray();
    }
}
