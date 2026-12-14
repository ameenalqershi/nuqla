using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Fleet;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Persistence.Configurations;
using Npgsql;

namespace Nuqla.IntegrationTests.CaptainOnboarding;

public sealed class CaptainReviewPersistenceTests
{
    private static readonly string Schema = "cap01_review_" + Guid.NewGuid().ToString("N");
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 1, 0, 0, TimeSpan.Zero);
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = Now;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private sealed class ReviewContext(DbContextOptions<ReviewContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model)
        {
            new UserAccountConfiguration().Configure(model.Entity<UserAccount>());
            model.Entity<UserAccount>().ToTable("accounts", Schema);
            FleetCatalogConfiguration.Configure(model, Schema);
            CaptainOnboardingConfiguration.Configure(model, Schema);
        }
    }

    private static ReviewContext Open(string cs) =>
        new(new DbContextOptionsBuilder<ReviewContext>().UseNpgsql(cs).Options);

    private static async Task<IDbContextTransaction> Begin(ReviewContext db)
    {
        var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({FleetTransaction.LockKey}, 0))");
            return tx;
        }
        catch { await tx.DisposeAsync(); throw; }
    }

    [Fact]
    public void PrivateMappingAndPolicyHaveNoImplicitApproval()
    {
        Assert.Throws<ArgumentException>(() => new DocumentRequirements(Guid.NewGuid(), 1, [], ["vehicle"]));
        Assert.Throws<ArgumentException>(() => new DocumentRequirements(Guid.NewGuid(), 1, ["id", "id"], ["vehicle"]));
        using var db = Open("Host=localhost;Database=nuqla_test;Username=test");
        var document = db.Model.FindEntityType(typeof(DocumentReview))!;
        Assert.Equal(Schema, document.GetSchema());
        Assert.True(document.FindProperty(nameof(DocumentReview.Version))!.IsConcurrencyToken);
        Assert.Contains(document.GetIndexes(), i => i.IsUnique &&
            i.Properties.Select(p => p.Name).SequenceEqual([nameof(DocumentReview.VerifiedFileId)]));
        Assert.All(db.Model.GetEntityTypes(), entity => Assert.Equal(Schema, entity.GetSchema()));
        Assert.Contains("ck_document_decision", db.Database.GenerateCreateScript());
    }

    [PostgresFact]
    public async Task DurableEvidenceRequiresExplicitApprovalAndCannotSurviveRevocationOrSupersession()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var connection = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", connection.Database ?? "", StringComparison.Ordinal);
        var cs = connection.ConnectionString;
        var captain = Guid.NewGuid();
        var other = Guid.NewGuid();
        var vehicle = Guid.NewGuid();
        var reviewer = Guid.NewGuid();
        var identityDocument = Guid.NewGuid();
        var vehicleDocument = Guid.NewGuid();
        var clock = new Clock();
        var policy = new DocumentRequirements(Guid.NewGuid(), 1, ["id"], ["vehicle"]);
        var ct = CancellationToken.None;

        try
        {
            await using (var db = Open(cs))
            {
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
                var category = new FleetCategory(Guid.NewGuid(), "Category", 4, true, null);
                db.Add(category);
                db.Add(new UserAccount(captain, "+967700000001", "captain", Now));
                db.Add(new UserAccount(other, "+967700000002", "captain", Now));
                db.Add(new RegisteredVehicle(vehicle, captain, category, "Make", "Model", "Plate", "Color", 4, 2020));
                await db.SaveChangesAsync(ct);

                var store = new CaptainReviewStore(db, policy, clock);
                await Assert.ThrowsAsync<InvalidOperationException>(() => store.CaptainAsync(captain, ct));
                await using (var tx = await Begin(db))
                {
                    Assert.Null(await store.CaptainAsync(captain, ct));
                    await store.StageSubmissionAsync(new DocumentReview(identityDocument, captain, null, null, "id",
                        Guid.NewGuid(), Now, Now.AddHours(1)), ct);
                    await Assert.ThrowsAsync<InvalidOperationException>(() => store.CaptainAsync(captain, ct));
                    await db.SaveChangesAsync(ct);
                    var pending = Assert.IsType<CaptainReviewEvidence>(await store.CaptainAsync(captain, ct));
                    Assert.False(pending.Approved);
                    await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        store.StageCaptainApprovalAsync(captain, pending.ReviewVersion, reviewer, Guid.NewGuid(), ct));
                    await store.StageDecisionAsync(captain, identityDocument, 1, true, false,
                        reviewer, Guid.NewGuid(), null, ct);
                    await db.SaveChangesAsync(ct);
                    Assert.False((await store.CaptainAsync(captain, ct))!.Approved);
                    await store.StageSubmissionAsync(new DocumentReview(vehicleDocument, captain, vehicle, 1, "vehicle",
                        Guid.NewGuid(), Now, Now.AddMinutes(30)), ct);
                    await db.SaveChangesAsync(ct);
                    await store.StageDecisionAsync(captain, vehicleDocument, 1, true, false,
                        reviewer, Guid.NewGuid(), null, ct);
                    await db.SaveChangesAsync(ct);
                    var before = (await store.CaptainAsync(captain, ct))!;
                    await store.StageCaptainApprovalAsync(captain, before.ReviewVersion, reviewer, Guid.NewGuid(), ct);
                    await db.SaveChangesAsync(ct);
                    var authority = new ReviewedFleetApprovalAuthority(store, clock);
                    Assert.True(await authority.CaptainApprovedAsync(captain, ct));
                    Assert.True(await authority.VehicleDocumentsVerifiedAsync(captain, vehicle, 1, ct));
                    Assert.False(await authority.VehicleDocumentsVerifiedAsync(captain, vehicle, 2, ct));
                    Assert.False(await authority.VehicleDocumentsVerifiedAsync(other, vehicle, 1, ct));
                    await tx.CommitAsync(ct);
                }
            }
            long approvedRevision;
            await using (var db = Open(cs))
            await using (var tx = await Begin(db))
            {
                var store = new CaptainReviewStore(db, policy, clock);
                var authority = new ReviewedFleetApprovalAuthority(store, clock);
                var approved = (await store.CaptainAsync(captain, ct))!;
                approvedRevision = approved.ReviewVersion;
                Assert.True(approved.Approved);
                Assert.Equal(Now.AddHours(1), approved.ValidUntil);
                clock.Current = Now.AddMinutes(30);
                Assert.False(await authority.VehicleDocumentsVerifiedAsync(captain, vehicle, 1, ct));
                clock.Current = Now.AddMinutes(1);
                await store.StageDecisionAsync(captain, identityDocument, 2, false, true,
                    reviewer, Guid.NewGuid(), "revoked", ct);
                await db.SaveChangesAsync(ct);
                Assert.False(await authority.CaptainApprovedAsync(captain, ct));
                // Dispose without commit: both review and aggregate revision roll back.
            }
            await using (var db = Open(cs))
            await using (var tx = await Begin(db))
            {
                var store = new CaptainReviewStore(db, policy, clock);
                Assert.True((await store.CaptainAsync(captain, ct))!.Approved);
                Assert.Equal(approvedRevision, (await store.CaptainAsync(captain, ct))!.ReviewVersion);
                await store.StageSubmissionAsync(new DocumentReview(Guid.NewGuid(), captain, null, null, "id",
                    Guid.NewGuid(), clock.Current, Now.AddHours(2)), ct);
                await db.SaveChangesAsync(ct);
                Assert.False((await store.CaptainAsync(captain, ct))!.Approved);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    store.StageDecisionAsync(captain, identityDocument, 2, false, true,
                        reviewer, Guid.NewGuid(), "old", ct));
                await tx.CommitAsync(ct);
            }
            await using (var db = Open(cs))
            await using (var tx = await Begin(db))
            {
                var store = new CaptainReviewStore(db, policy, clock);
                var current = (await store.CaptainAsync(captain, ct))!;
                Assert.False(current.Approved);
                Assert.True(current.ReviewVersion > approvedRevision);
                Assert.Null(current.ValidUntil);
            }
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(cs);
            await cleanup.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand("DROP SCHEMA IF EXISTS " +
                builder.QuoteIdentifier(Schema) + " CASCADE", cleanup);
            await command.ExecuteNonQueryAsync(ct);
        }
    }
}
