using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.Persistence.Configurations;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class ReportExportPersistenceTests
{
    private static readonly string Schema = "report_test_" + Guid.NewGuid().ToString("N");
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Mapping_is_valid_without_changing_production_snapshot()
    {
        using var db = new ReportingContext(new DbContextOptionsBuilder<ReportingContext>()
            .UseNpgsql("Host=localhost;Database=nuqla_test;Username=nuqla_test").Options);
        var ddl = db.Database.GenerateCreateScript();
        Assert.Contains("ck_report_export_ready", ddl);
        Assert.Contains("jsonb", ddl);
        Assert.Contains("ck_report_export_artifact", ddl);
        Assert.Contains("ck_report_export_deleted", ddl);
    }

    [PostgresFact]
    public async Task Durable_exports_are_owner_scoped_atomic_and_reject_stale_transitions()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var builder = new NpgsqlConnectionStringBuilder(connection);
        Assert.EndsWith("_test", builder.Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<ReportingContext>().UseNpgsql(builder.ConnectionString).Options;
        var owner = Guid.NewGuid();
        var selection = new ReportSelection("trips", Now, Now.AddDays(1), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), "completed");
        var export = new ReportExport(owner, selection, "csv");
        var rolledBack = new ReportExport(owner, selection, "pdf");

        await using var setup = new ReportingContext(options);
        try
        {
            await using (var sql = new NpgsqlConnection(builder.ConnectionString))
            {
                await sql.OpenAsync();
                await using var create = new NpgsqlCommand(setup.Database.GenerateCreateScript(), sql);
                await create.ExecuteNonQueryAsync();
            }
            await using (var tx = await setup.Database.BeginTransactionAsync())
            {
                new ReportExportRepository(setup).Add(export);
                await setup.SaveChangesAsync();
                await tx.CommitAsync();
            }
            await using (var rollback = new ReportingContext(options))
            {
                await using var tx = await rollback.Database.BeginTransactionAsync();
                new ReportExportRepository(rollback).Add(rolledBack);
                await rollback.SaveChangesAsync();
                await tx.RollbackAsync();
            }
            await using (var claimContext = new ReportingContext(options))
            {
                var queue = new ReportExportQueue(claimContext);
                Assert.Null(await queue.ClaimNextAsync("pdf", default));
                await using var claim = await queue.ClaimNextAsync("csv", default);
                Assert.NotNull(claim);
                Assert.Equal(export.Id, claim.Export.Id);
                Assert.Equal(ReportExportStatus.Running, claim.Export.Status);
                // No commit: disposal must restore queued state.
            }
            await using var first = new ReportingContext(options);
            await using var second = new ReportingContext(options);
            var repo = new ReportExportRepository(first);
            Assert.Null(await repo.FindOwnedAsync(Guid.NewGuid(), export.Id, default));
            Assert.Null(await repo.FindOwnedAsync(owner, rolledBack.Id, default));
            var loaded = Assert.IsType<ReportExport>(await repo.FindOwnedAsync(owner, export.Id, default));
            Assert.Equal(selection, loaded.Selection);
            Assert.Equal(ReportExportStatus.Queued, loaded.Status);

            var a = await first.Set<ReportExport>().SingleAsync(x => x.Id == export.Id);
            var b = await second.Set<ReportExport>().SingleAsync(x => x.Id == export.Id);
            a.Start();
            await first.SaveChangesAsync();
            b.Start();
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
            var expiry = Now.AddMinutes(5).AddTicks(7);
            a.Complete(Now, expiry);
            await first.SaveChangesAsync();

            await using var verify = new ReportingContext(options);
            var ready = Assert.IsType<ReportExport>(await new ReportExportRepository(verify).FindOwnedAsync(owner, export.Id, default));
            Assert.Equal(expiry.AddTicks(-7), ready.ExpiresAt);
            Assert.True(ready.CanDownload(owner, Now));
            Assert.False(ready.CanDownload(owner, expiry));
            Assert.False(ready.CanDownload(Guid.NewGuid(), Now));
            Assert.Equal(export.Id, ready.Id);
            var retention = new ExpiredReportArtifacts(verify);
            Assert.Empty(await retention.ReadExpiredAsync(Now,10,default));
            var cutoff = ready.ExpiresAt!.Value;
            Assert.Equal(export.Id,Assert.Single(await retention.ReadExpiredAsync(cutoff,10,default)).Id);
            Assert.False(await retention.MarkDeletedAsync(export.Id,Now,default));
            Assert.True(await retention.MarkDeletedAsync(export.Id,cutoff,default));
            Assert.False(await retention.MarkDeletedAsync(export.Id,cutoff,default));
            Assert.Empty(await retention.ReadExpiredAsync(cutoff,10,default));
            var deleted = Assert.IsType<ReportExport>(await new ReportExportRepository(verify).FindOwnedAsync(owner,export.Id,default));
            Assert.Equal(cutoff,deleted.ArtifactDeletedAt);
            Assert.Equal(cutoff,deleted.ExpiresAt);
            Assert.False(deleted.CanDownload(owner,Now)); // Clock rollback cannot re-enable a deleted artifact.
            using var identifiers = new NpgsqlCommandBuilder();
            var table = identifiers.QuoteIdentifier(Schema) + ".exports";
            await using var invalidConnection = new NpgsqlConnection(builder.ConnectionString);
            await invalidConnection.OpenAsync();
            await using var invalid = new NpgsqlCommand(
                "UPDATE " + table + " SET status = 'Ready', artifact_key = NULL WHERE id = @id", invalidConnection);
            invalid.Parameters.AddWithValue("id", export.Id);
            var error = await Assert.ThrowsAsync<PostgresException>(() => invalid.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(builder.ConnectionString);
            await cleanup.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var drop = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private sealed class ReportingContext(DbContextOptions<ReportingContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model) => ReportingConfiguration.Configure(model, Schema);
    }
}
