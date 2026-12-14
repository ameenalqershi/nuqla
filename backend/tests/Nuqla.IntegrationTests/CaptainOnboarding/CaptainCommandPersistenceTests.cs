using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Persistence.Configurations;
using Npgsql;

namespace Nuqla.IntegrationTests.CaptainOnboarding;

public sealed class CaptainCommandPersistenceTests
{
    private static readonly string Schema = "cap01_commands_" + Guid.NewGuid().ToString("N");
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 1, 0, 0, TimeSpan.Zero);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    // Same production foundation, unit of work, command store and review mapping.
    // Only the schema relocation and authority ports are test-specific.
    public sealed class IsolatedModel(ModelCustomizerDependencies dependencies)
        : RelationalModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder model, DbContext context)
        {
            base.Customize(model, context);
            if (model.Model.FindEntityType(typeof(DocumentReview)) is null)
                CaptainOnboardingConfiguration.Configure(model);
            foreach (var entity in model.Model.GetEntityTypes())
                if (entity.GetTableName() is not null) entity.SetSchema(Schema);
        }
    }

    private static NuqlaDbContext Open(string cs)
    {
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs);
        options.ReplaceService<IModelCustomizer, IsolatedModel>();
        return new NuqlaDbContext(options.Options);
    }

    private sealed class Ports(VerifiedCaptainDocument proof) :
        ICaptainDocumentAuthority, ICaptainReviewDecisionAuthority, ICaptainCommandAccess
    {
        public bool Access { get; set; } = true;
        public Guid? Audit { get; set; } = Guid.NewGuid();
        public int FileReads { get; private set; }
        public int Decisions { get; private set; }
        public Task<VerifiedCaptainDocument?> ReadVerifiedAsync(AuthenticatedActor actor, Guid uploadId, CancellationToken ct)
        {
            FileReads++;
            return Task.FromResult<VerifiedCaptainDocument?>(proof);
        }
        public Task<bool> CanAccessDocumentAsync(AuthenticatedActor actor, Guid documentId, CancellationToken ct) =>
            Task.FromResult(Access);
        public Task<bool> CanAccessCaptainAsync(AuthenticatedActor actor, Guid captainId, CancellationToken ct) =>
            Task.FromResult(Access);
        public Task<Guid?> AuthorizeDocumentAndStageAuditAsync(AuthenticatedActor actor,
            CaptainDocumentDecisionFacts facts, CancellationToken ct)
        { Decisions++; return Task.FromResult(Audit); }
        public Task<Guid?> AuthorizeCaptainAndStageAuditAsync(AuthenticatedActor actor,
            CaptainApprovalFacts facts, CancellationToken ct)
        { Decisions++; return Task.FromResult(Audit); }
        public Task<bool> CanSubmitAsync(AuthenticatedActor actor, Guid uploadId, CancellationToken ct) =>
            Task.FromResult(Access);
        public Task<bool> CanReviewDocumentAsync(AuthenticatedActor actor, Guid documentId, CancellationToken ct) =>
            Task.FromResult(Access);
        public Task<bool> CanReviewCaptainAsync(AuthenticatedActor actor, Guid captainId, CancellationToken ct) =>
            Task.FromResult(Access);
    }

    [Fact]
    public void ModelIsRelocatedIncludingFoundationReplayRecords()
    {
        using var db = Open("Host=localhost;Database=nuqla_test;Username=test");
        Assert.All(db.Model.GetEntityTypes().Where(x => x.GetTableName() is not null),
            entity => Assert.Equal(Schema, entity.GetSchema()));
        Assert.Contains("idempotency_records", db.Database.GenerateCreateScript());
        Assert.Contains("review_decisions", db.Database.GenerateCreateScript());
    }

    [PostgresFact]
    public async Task RealReplayStoreCommitsOnceRejectsChangedPayloadAndRollsBackFailedDecision()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var pg = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", pg.Database ?? "", StringComparison.Ordinal);
        var cs = pg.ConnectionString;
        var captain = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "captain", []);
        var control = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "control",
            ["cap-01.reviewDocument", "cap-01.reviewCaptain"]);
        var policy = new DocumentRequirements(Guid.NewGuid(), 1, ["id"], ["vehicle"]);
        var clock = new Clock();
        var proof = new VerifiedCaptainDocument(Guid.NewGuid(), Guid.NewGuid(), captain.Id,
            "id", null, null, Now.AddHours(1), policy.Id, policy.Version);
        var ports = new Ports(proof);
        var input = new DocumentInput("id", proof.UploadId);
        const string submitKey = "cap01-real-submit-001";
        const string reviewKey = "cap01-real-review-001";
        const string approveKey = "cap01-real-approve-001";
        var ct = CancellationToken.None;
        CaptainReviewCommands Commands(NuqlaDbContext db) =>
            new(new IdempotentCommand(db, new EfUnitOfWork(db), clock),
                new AuthorizedCaptainReviewParticipant(db, policy, clock, ports, ports), ports);

        try
        {
            await using (var db = Open(cs))
            {
                await using var connection = new NpgsqlConnection(cs);
                await connection.OpenAsync(ct);
                await using var ddl = new NpgsqlCommand(db.Database.GenerateCreateScript(), connection);
                await ddl.ExecuteNonQueryAsync(ct);
                db.Add(new UserAccount(captain.Id, "+967700000001", "captain", Now));
                await db.SaveChangesAsync(ct);
            }
            Guid document;
            await using (var db = Open(cs))
            {
                document = await Commands(db).SubmitAsync(captain, input, submitKey, ct);
                Assert.NotEqual(Guid.Empty, document);
                Assert.Null(db.Database.CurrentTransaction);
            }
            await using (var db = Open(cs))
            {
                Assert.Equal(document, await Commands(db).SubmitAsync(captain, input, submitKey, ct));
                Assert.Equal(1, ports.FileReads);
                var mismatch = await Assert.ThrowsAsync<AppFault>(() => Commands(db).SubmitAsync(
                    captain, input with { ExpiresAt = Now.AddDays(2) }, submitKey, ct));
                Assert.Equal("idempotency_conflict", mismatch.Code);
                ports.Access = false;
                Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
                    Commands(db).SubmitAsync(captain, input, submitKey, ct))).Status);
                ports.Access = true;
                Assert.Single(await db.Set<DocumentReview>().ToListAsync(ct));
                Assert.Single(await db.IdempotencyRecords.ToListAsync(ct));
            }
            await using (var db = Open(cs))
            {
                ports.Audit = null;
                Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
                    Commands(db).ApproveDocumentAsync(control, document, 1, reviewKey, ct))).Status);
            }
            await using (var db = Open(cs))
            {
                Assert.Equal(DocumentReviewState.Pending, (await db.Set<DocumentReview>().SingleAsync(ct)).State);
                Assert.Empty(await db.Set<ReviewDecisionRecord>().ToListAsync(ct));
                Assert.Single(await db.IdempotencyRecords.ToListAsync(ct));
                ports.Audit = Guid.NewGuid();
                Assert.Equal(document, await Commands(db).ApproveDocumentAsync(control, document, 1, reviewKey, ct));
            }
            long revision;
            await using (var db = Open(cs))
            {
                Assert.Equal(document, await Commands(db).ApproveDocumentAsync(control, document, 1, reviewKey, ct));
                Assert.Equal(2, ports.Decisions);
                Assert.Equal("idempotency_conflict", (await Assert.ThrowsAsync<AppFault>(() =>
                    Commands(db).ApproveDocumentAsync(control, document, 2, reviewKey, ct))).Code);
                revision = (await db.Set<CaptainReviewRevision>().SingleAsync(ct)).Version;
                ports.Audit = Guid.NewGuid();
                Assert.Equal(captain.Id, await Commands(db).ApproveCaptainAsync(control, captain.Id, revision, approveKey, ct));
            }
            await using (var db = Open(cs))
            {
                Assert.Equal(captain.Id, await Commands(db).ApproveCaptainAsync(control, captain.Id, revision, approveKey, ct));
                Assert.Equal(3, ports.Decisions);
                Assert.Equal(2, await db.Set<ReviewDecisionRecord>().CountAsync(ct));
                Assert.Equal(3, await db.IdempotencyRecords.CountAsync(ct));
                Assert.True((await db.Set<CaptainReviewRevision>().SingleAsync(ct)).ApprovedFor(policy.Id, policy.Version));
                Assert.All(await db.IdempotencyRecords.ToListAsync(ct), row =>
                    Assert.True(Guid.TryParse(System.Text.Json.JsonSerializer.Deserialize<string>(row.ResponseJson), out _)));
            }
        }
        finally
        {
            await using var connection = new NpgsqlConnection(cs);
            await connection.OpenAsync(ct);
            using var builder = new NpgsqlCommandBuilder();
            await using var cleanup = new NpgsqlCommand("DROP SCHEMA IF EXISTS " + builder.QuoteIdentifier(Schema) + " CASCADE", connection);
            await cleanup.ExecuteNonQueryAsync(ct);
        }
    }
}
