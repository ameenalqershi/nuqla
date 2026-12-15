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
        Assert.Equal(new[] {"document_reviews","review_decisions","review_revisions"},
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
            db.AddRange(captain, rider, reviewer, session, category, vehicle, tariff, quote, ticket, export);
            await db.SaveChangesAsync();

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
            var before = await Snapshot(pg.ConnectionString, ["authorization"]);
            var priorHistory = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            await DatabaseMigrator.MigrateAsync(db);
            await DatabaseMigrator.MigrateAsync(db);
            Assert.False(db.Database.HasPendingModelChanges());
            var history = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            Assert.Equal(priorHistory, history.Take(priorHistory.Length));
            Assert.EndsWith("_ResourceAuthorizationStorage", history.Last());
            Assert.Equal(before, await Snapshot(pg.ConnectionString, ["authorization"]));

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
            Assert.Equal(before, await Snapshot(pg.ConnectionString, ["authorization"]));
            await db.GetService<IMigrator>().MigrateAsync(previous);
            Assert.Equal(priorHistory, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            Assert.Equal(before, await Snapshot(pg.ConnectionString, ["authorization"]));
            await DatabaseMigrator.MigrateAsync(db);
            db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<ResourceGrant>().ToListAsync());
            Assert.Equal(history, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            Assert.Equal(before, await Snapshot(pg.ConnectionString, ["authorization"]));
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

    private static async Task<string[]> Snapshot(string cs, string[]? excludedSchemas = null)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        var tables = new List<(string Schema,string Name)>();
        await using (var command = new NpgsqlCommand("""
            SELECT schemaname, tablename FROM pg_tables
            WHERE schemaname NOT IN ('pg_catalog','information_schema')
              AND NOT (schemaname = ANY(@excluded))
              AND schemaname NOT LIKE 'pg_%'
              AND NOT (schemaname = 'foundation' AND tablename = '__ef_migrations')
            ORDER BY schemaname, tablename
            """, conn))
        {
            command.Parameters.AddWithValue("excluded", excludedSchemas ?? ["captain_onboarding", "authorization"]);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) tables.Add((reader.GetString(0),reader.GetString(1)));
        }
        var rows = new List<string>();
        using var identifier = new NpgsqlCommandBuilder();
        foreach (var (schema,name) in tables)
        {
            var table = identifier.QuoteIdentifier(schema) + "." + identifier.QuoteIdentifier(name);
            await using var cmd = new NpgsqlCommand(
                $"SELECT COALESCE(jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t)::text), '[]'::jsonb)::text FROM {table} t",conn);
            rows.Add(table + ":" + (string?)await cmd.ExecuteScalarAsync());
        }
        return rows.ToArray();
    }
}
