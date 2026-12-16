using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Application.Fleet;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Fleet;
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
            FleetDutyConfiguration.Configure(model.Entity<FleetDutyRecord>(), Schema);
            CaptainOnboardingConfiguration.Configure(model, Schema);
        }
    }

    private static ReviewContext Open(string cs) =>
        new(new DbContextOptionsBuilder<ReviewContext>().UseNpgsql(cs).Options);

    private static async Task<IDbContextTransaction> Begin(ReviewContext db, CancellationToken ct = default)
    {
        var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({FleetTransaction.LockKey}, 0))", ct);
            return tx;
        }
        catch { await tx.DisposeAsync(); throw; }
    }

    // Test-local transaction adapter for the isolated schema. The actual candidate
    // service, review store, catalog, duty store and PostgreSQL lock are unchanged.
    private sealed class ReviewWork(ReviewContext db) : IUnitOfWork
    {
        public async Task<IWorkTransaction> BeginAsync(string lockKey, CancellationToken ct)
        {
            if (lockKey != FleetTransaction.LockKey) throw new InvalidOperationException("Unexpected lock.");
            return new Transaction(db, await Begin(db, ct));
        }
        public async Task SaveAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);
        private sealed class Transaction(ReviewContext db, IDbContextTransaction tx) : IWorkTransaction
        {
            public async Task CommitAsync(CancellationToken ct)
            {
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            public ValueTask DisposeAsync() => tx.DisposeAsync();
        }
    }

    private static FleetDispatchService Dispatch(ReviewContext db, DocumentRequirements policy, TimeProvider clock)
    {
        var catalog = new EfFleetCatalogStore(db);
        var authority = new ReviewedFleetApprovalAuthority(new CaptainReviewStore(db, policy, clock), clock);
        return new FleetDispatchService(catalog, new EfFleetDutyStore(db),
            new CatalogEligibilitySource(catalog, authority), clock);
    }

    // Observe a real queued PostgreSQL advisory-lock request, rather than assume
    // a Task.Delay implies the second writer has reached the transaction fence.
    private static async Task WaitForFleetLock(string cs, int pid, CancellationToken ct)
    {
        await using var observer = new NpgsqlConnection(cs);
        await observer.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT 1 FROM pg_locks WHERE pid = @pid
                AND locktype = 'advisory' AND NOT granted AND objsubid = 1
                AND classid::bigint = ((hashtextextended(@key, 0) >> 32) & 4294967295)
                AND objid::bigint = (hashtextextended(@key, 0) & 4294967295))
            """, observer);
        command.Parameters.AddWithValue("pid", pid);
        command.Parameters.AddWithValue("key", FleetTransaction.LockKey);
        while (!(bool)(await command.ExecuteScalarAsync(ct))!)
            await Task.Delay(20, ct);
    }

    private static async Task WaitForAccountWriter(string cs, int pid, CancellationToken ct)
    {
        await using var observer = new NpgsqlConnection(cs);
        await observer.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT 1 FROM pg_locks WHERE pid = @pid
                AND NOT granted AND locktype IN ('transactionid', 'tuple'))
            """, observer);
        command.Parameters.AddWithValue("pid", pid);
        while (!(bool)(await command.ExecuteScalarAsync(ct))!)
            await Task.Delay(20, ct);
    }

    // Explicitly controlled ports for command-boundary tests. No production
    // private storage or ID-02 authorization is implied by these test doubles.
    private sealed class ControlledAuthorities : ICaptainDocumentAuthority, ICaptainReviewDecisionAuthority
    {
        public VerifiedCaptainDocument? Proof { get; set; }
        public bool Scope { get; set; }
        public Guid? Audit { get; set; }
        public CaptainDocumentDecisionFacts? DocumentFacts { get; private set; }
        public CaptainApprovalFacts? ApprovalFacts { get; private set; }
        public Task<VerifiedCaptainDocument?> ReadVerifiedAsync(AuthenticatedActor actor, DocumentInput request,
            CancellationToken ct) => Task.FromResult(Proof);
        public Task<bool> CanAccessDocumentAsync(AuthenticatedActor actor, Guid documentId,
            CancellationToken ct) => Task.FromResult(Scope);
        public Task<bool> CanAccessCaptainAsync(AuthenticatedActor actor, Guid captainId,
            CancellationToken ct) => Task.FromResult(Scope);
        public Task<Guid?> AuthorizeDocumentAndStageAuditAsync(AuthenticatedActor actor,
            CaptainDocumentDecisionFacts facts, CancellationToken ct)
        {
            DocumentFacts = facts;
            return Task.FromResult(Audit);
        }
        public Task<Guid?> AuthorizeCaptainAndStageAuditAsync(AuthenticatedActor actor,
            CaptainApprovalFacts facts, CancellationToken ct)
        {
            ApprovalFacts = facts;
            return Task.FromResult(Audit);
        }
    }

    [Fact]
    public async Task UnauthorizedRolesAndMissingSessionCannotReachStorage()
    {
        var actor = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var participant = new AuthorizedCaptainReviewParticipant(null!, null!, null!, null!, null!);
        var ct = CancellationToken.None;
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => participant.StageSubmissionAsync(
            actor, Guid.NewGuid(), new DocumentInput("id", Guid.NewGuid()), ct))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => participant.StageSubmissionAsync(
            actor with { Role = "captain", SessionId = Guid.Empty }, Guid.NewGuid(), new DocumentInput("id", Guid.NewGuid()), ct))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => participant.StageDocumentDecisionAsync(
            actor with { Role = "control" }, Guid.NewGuid(), 1, "approve", null, ct))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => participant.StageCaptainApprovalAsync(
            actor with { Role = "control", Permissions = ["cap-01.reviewDocument"] }, Guid.NewGuid(), 1, ct))).Status);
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
        var replacementDocument = Guid.NewGuid();
        var rolledBackAudit = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var clock = new Clock();
        var policy = new DocumentRequirements(Guid.NewGuid(), 1, ["id"], ["vehicle"]);
        var ct = CancellationToken.None;

        try
        {
            await using (var db = Open(cs))
            {
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript(), ct);
                var category = new FleetCategory(categoryId, "Category", 4, true, null);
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
                    var file = new VerifiedCaptainDocument(Guid.NewGuid(), Guid.NewGuid(), captain, "id", null, null,
                        Now.AddHours(1), policy.Id, policy.Version);
                    var ports = new ControlledAuthorities();
                    var commands = new AuthorizedCaptainReviewParticipant(db, policy, clock, ports, ports);
                    var owner = new AuthenticatedActor(captain, Guid.NewGuid(), "captain", []);
                    var control = new AuthenticatedActor(reviewer, Guid.NewGuid(), "control",
                        ["cap-01.reviewDocument", "cap-01.reviewCaptain"]);
                    var input = new DocumentInput("id", file.UploadId);
                    Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() =>
                        commands.StageSubmissionAsync(owner, identityDocument, input, ct))).Status);
                    ports.Proof = file with { CaptainId = other };
                    Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() =>
                        commands.StageSubmissionAsync(owner, identityDocument, input, ct))).Status);
                    ports.Proof = file with { PolicyVersion = policy.Version + 1 };
                    Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                        commands.StageSubmissionAsync(owner, identityDocument, input, ct))).Status);
                    ports.Proof = file;
                    Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                        commands.StageSubmissionAsync(owner, identityDocument, input with { ExpiresAt = Now.AddDays(10) }, ct))).Status);
                    Assert.Empty(await db.Set<DocumentReview>().ToListAsync(ct));
                    var submitted = await commands.StageSubmissionAsync(owner, identityDocument, input, ct);
                    Assert.Equal(file.VerifiedFileId, submitted.VerifiedFileId);
                    Assert.Equal(file.ExpiresAt, submitted.ExpiresAt);
                    Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                        commands.StageSubmissionAsync(owner, Guid.NewGuid(), input, ct))).Status);
                    var pending = Assert.IsType<CaptainReviewEvidence>(await store.CaptainAsync(captain, ct));
                    Assert.False(pending.Approved);
                    await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        store.StageCaptainApprovalAsync(captain, pending.ReviewVersion, reviewer, Guid.NewGuid(), ct));
                    Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
                        commands.StageDocumentDecisionAsync(control, Guid.NewGuid(), 1, "approve", null, ct))).Status);
                    Assert.Null(ports.DocumentFacts);
                    ports.Scope = true;
                    Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
                        commands.StageDocumentDecisionAsync(control, identityDocument, 1, "approve", null, ct))).Status);
                    Assert.Equal(DocumentReviewState.Pending, (await db.Set<DocumentReview>().AsNoTracking().SingleAsync(ct)).State);
                    ports.Audit = Guid.NewGuid();
                    await commands.StageDocumentDecisionAsync(control, identityDocument, 1, "approve", null, ct);
                    Assert.Equal(new CaptainDocumentDecisionFacts(captain, identityDocument, 1, file.VerifiedFileId,
                        "id", null, null, file.ExpiresAt, "approve", null, policy.Id, policy.Version), ports.DocumentFacts);
                    Assert.False((await store.CaptainAsync(captain, ct))!.Approved);
                    await store.StageSubmissionAsync(new DocumentReview(vehicleDocument, captain, vehicle, 1, "vehicle",
                        Guid.NewGuid(), Now, Now.AddMinutes(30)), ct);
                    await Assert.ThrowsAsync<InvalidOperationException>(() => store.CaptainAsync(captain, ct));
                    await db.SaveChangesAsync(ct);
                    await store.StageDecisionAsync(captain, vehicleDocument, 1, true, false,
                        reviewer, Guid.NewGuid(), null, ct);
                    await db.SaveChangesAsync(ct);
                    var before = (await store.CaptainAsync(captain, ct))!;
                    ports.Audit = null;
                    Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
                        commands.StageCaptainApprovalAsync(control, captain, before.ReviewVersion, ct))).Status);
                    ports.Audit = Guid.NewGuid();
                    await commands.StageCaptainApprovalAsync(control, captain, before.ReviewVersion, ct);
                    Assert.Equal(new CaptainApprovalFacts(captain, before.ReviewVersion, file.ExpiresAt,
                        policy.Id, policy.Version), ports.ApprovalFacts);
                    var authority = new ReviewedFleetApprovalAuthority(store, clock);
                    Assert.True(await authority.CaptainApprovedAsync(captain, ct));
                    Assert.True(await authority.VehicleDocumentsVerifiedAsync(captain, vehicle, 1, ct));
                    Assert.False(await authority.VehicleDocumentsVerifiedAsync(captain, vehicle, 2, ct));
                    Assert.False(await authority.VehicleDocumentsVerifiedAsync(other, vehicle, 1, ct));
                    var car = await db.Set<RegisteredVehicle>().SingleAsync(x => x.Id == vehicle, ct);
                    car.Review(1, true, category, true);
                    await db.SaveChangesAsync(ct);
                    var eligibility = new CatalogEligibilitySource(new EfFleetCatalogStore(db), authority);
                    var current = (await eligibility.GetAsync(captain, ct))!;
                    var duties = new EfFleetDutyStore(db);
                    var duty = await duties.LoadAsync(captain, ct);
                    duty.GoOnline(1, current.CaptainApproved, current.Vehicle!, Now);
                    await duties.StageAsync(duty, 1, ct);
                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                }
            }
            FleetCandidate initialCandidate;
            await using (var db = Open(cs))
            {
                var dispatch = Dispatch(db, policy, clock);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    dispatch.FindCandidatesAsync(categoryId, 1, null, 10, TimeSpan.FromMinutes(2), ct));
                initialCandidate = Assert.Single((await dispatch.FindCandidatesWithEvidenceAsync(
                    new ReviewWork(db), categoryId, 1, null, 10, TimeSpan.FromMinutes(2), ct)).Candidates);
                Assert.Equal(captain, initialCandidate.CaptainId);
                Assert.Equal(vehicle, initialCandidate.VehicleId);
                Assert.Null(db.Database.CurrentTransaction);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct));
            }
            // A writer using only identity storage (not the advisory fleet lock)
            // cannot suspend the account between a verified review and assignment.
            await using (var holder = Open(cs))
            await using (var held = await Begin(holder))
            {
                var source = new CaptainReviewStore(holder, policy, clock);
                Assert.True((await source.CaptainAsync(captain, ct))!.Approved);
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await using var writer = Open(cs);
                await writer.Database.OpenConnectionAsync(deadline.Token);
                var pid = ((NpgsqlConnection)writer.Database.GetDbConnection()).ProcessID;
                async Task AttemptSuspend()
                {
                    await using var writerTx = await writer.Database.BeginTransactionAsync(deadline.Token);
                    var account = await writer.Set<UserAccount>().SingleAsync(x => x.Id == captain, deadline.Token);
                    account.Suspend();
                    await writer.SaveChangesAsync(deadline.Token);
                    // Roll back deliberately: preserve the later revocation race fixture.
                }
                var competing = AttemptSuspend();
                await WaitForAccountWriter(cs, pid, deadline.Token);
                Assert.False(competing.IsCompleted);
                Assert.True((await source.CaptainAsync(captain, deadline.Token))!.Approved);
                await held.CommitAsync(deadline.Token);
                await competing;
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
                Assert.True(await new CaptainReviewDutyParticipant(db, policy, clock).StageDecisionAsync(
                    captain, identityDocument, 2, false, true, reviewer, rolledBackAudit, "revoked", ct));
                Assert.False(await authority.CaptainApprovedAsync(captain, ct));
                Assert.Equal(DutyState.Offline, (await new EfFleetDutyStore(db).ReadAsync(captain, ct)).Snapshot.State);
                Assert.Equal(4, await db.Set<ReviewDecisionRecord>().CountAsync(ct));
                Assert.True(await db.Set<ReviewDecisionRecord>().AnyAsync(x => x.AuditId == rolledBackAudit, ct));
                // Dispose without commit: both review and aggregate revision roll back.
            }
            await using (var db = Open(cs))
            await using (var tx = await Begin(db))
            {
                var store = new CaptainReviewStore(db, policy, clock);
                Assert.True((await store.CaptainAsync(captain, ct))!.Approved);
                Assert.Equal(approvedRevision, (await store.CaptainAsync(captain, ct))!.ReviewVersion);
                Assert.Equal(DutyState.Online, (await new EfFleetDutyStore(db).ReadAsync(captain, ct)).Snapshot.State);
                Assert.False(await db.Set<ReviewDecisionRecord>().AnyAsync(x => x.AuditId == rolledBackAudit, ct));
                Assert.Equal(3, await db.Set<ReviewDecisionRecord>().CountAsync(ct));
                Assert.True(await new CaptainReviewDutyParticipant(db, policy, clock).StageSubmissionAsync(
                    new DocumentReview(replacementDocument, captain, null, null, "id",
                    Guid.NewGuid(), clock.Current, Now.AddHours(2)), ct));
                Assert.Equal(DutyState.Offline, (await new EfFleetDutyStore(db).ReadAsync(captain, ct)).Snapshot.State);
                Assert.False((await store.CaptainAsync(captain, ct))!.Approved);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    store.StageDecisionAsync(captain, identityDocument, 2, false, true,
                        reviewer, Guid.NewGuid(), "old", ct));
                // Replacement wins the shared lock. A competing assignment carrying
                // the prior candidate version must see the committed ineligibility.
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await using var waiter = Open(cs);
                await waiter.Database.OpenConnectionAsync(deadline.Token);
                var pid = ((NpgsqlConnection)waiter.Database.GetDbConnection()).ProcessID;
                async Task<AppFault> AttemptAssignment()
                {
                    await using var waitingTx = await Begin(waiter, deadline.Token);
                    return await Assert.ThrowsAsync<AppFault>(() => Dispatch(waiter, policy, clock)
                        .StageAssignmentAsync(captain, Guid.NewGuid(), categoryId, 1,
                            initialCandidate.DutyVersion, TimeSpan.FromMinutes(2), deadline.Token));
                }
                var competing = AttemptAssignment();
                await WaitForFleetLock(cs, pid, deadline.Token);
                Assert.False(competing.IsCompleted);
                await tx.CommitAsync(deadline.Token);
                Assert.Equal(412, (await competing).Status);
            }
            await using (var db = Open(cs))
            {
                Assert.Empty((await Dispatch(db, policy, clock).FindCandidatesWithEvidenceAsync(
                    new ReviewWork(db), categoryId, 1, null, 10, TimeSpan.FromMinutes(2), ct)).Candidates);
                Assert.Null(db.Database.CurrentTransaction);
            }
            await using (var db = Open(cs))
            await using (var tx = await Begin(db))
            {
                var store = new CaptainReviewStore(db, policy, clock);
                var current = (await store.CaptainAsync(captain, ct))!;
                Assert.False(current.Approved);
                Assert.True(current.ReviewVersion > approvedRevision);
                Assert.Null(current.ValidUntil);
                Assert.Equal(DutyState.Offline, (await new EfFleetDutyStore(db).ReadAsync(captain, ct)).Snapshot.State);
                Assert.Equal(3, await db.Set<ReviewDecisionRecord>().CountAsync(ct));
                var firstAudit = await db.Set<ReviewDecisionRecord>().Where(x => x.DocumentId == identityDocument)
                    .Select(x => x.AuditId).SingleAsync(ct);
                await Assert.ThrowsAsync<InvalidOperationException>(() => store.StageDecisionAsync(
                    captain, replacementDocument, 1, true, false, reviewer, firstAudit, null, ct));
                await store.StageDecisionAsync(captain, replacementDocument, 1, true, false,
                    reviewer, Guid.NewGuid(), null, ct);
                await db.SaveChangesAsync(ct);
                var revision = (await store.CaptainAsync(captain, ct))!.ReviewVersion;
                await store.StageCaptainApprovalAsync(captain, revision, reviewer, Guid.NewGuid(), ct);
                await db.SaveChangesAsync(ct);
                var catalog = new EfFleetCatalogStore(db);
                var duties = new EfFleetDutyStore(db);
                var eligibility = new CatalogEligibilitySource(catalog, new ReviewedFleetApprovalAuthority(store, clock));
                var facts = (await eligibility.GetAsync(captain, ct))!;
                var duty = await duties.LoadAsync(captain, ct);
                var version = duty.Snapshot.Version;
                duty.GoOnline(version, facts.CaptainApproved, facts.Vehicle!, clock.Current);
                await duties.StageAsync(duty, version, ct);
                await db.SaveChangesAsync(ct);
                var trip = Guid.NewGuid();
                var assigned = await new FleetDispatchService(catalog, duties, eligibility, clock)
                    .StageAssignmentAsync(captain, trip, facts.Vehicle!.CategoryId, 1,
                        duty.Snapshot.Version, TimeSpan.FromMinutes(2), ct);
                Assert.Equal(DutyState.Busy, assigned.State);
                await db.SaveChangesAsync(ct);
                // Assignment wins the lock. Revocation must wait, then preserve
                // the matching committed active trip while denying future eligibility.
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await using var waiter = Open(cs);
                await waiter.Database.OpenConnectionAsync(deadline.Token);
                var pid = ((NpgsqlConnection)waiter.Database.GetDbConnection()).ProcessID;
                async Task RevokeAfterAssignment()
                {
                    await using var waitingTx = await Begin(waiter, deadline.Token);
                    Assert.False(await new CaptainReviewDutyParticipant(waiter, policy, clock).StageDecisionAsync(
                        captain, replacementDocument, 2, false, true, reviewer, Guid.NewGuid(), "revoked", deadline.Token));
                    Assert.False((await new CaptainReviewStore(waiter, policy, clock).CaptainAsync(captain, deadline.Token))!.Approved);
                    var busy = (await new EfFleetDutyStore(waiter).ReadAsync(captain, deadline.Token)).Snapshot;
                    Assert.Equal(DutyState.Busy, busy.State);
                    Assert.Equal(trip, busy.AssignedTrip);
                    Assert.Equal(6, await waiter.Set<ReviewDecisionRecord>().CountAsync(deadline.Token));
                    await waitingTx.CommitAsync(deadline.Token);
                }
                var competing = RevokeAfterAssignment();
                await WaitForFleetLock(cs, pid, deadline.Token);
                Assert.False(competing.IsCompleted);
                await tx.CommitAsync(deadline.Token);
                await competing;
            }
            await using (var db = Open(cs))
            await using (var tx = await Begin(db))
            {
                Assert.False((await new CaptainReviewStore(db, policy, clock).CaptainAsync(captain, ct))!.Approved);
                Assert.Equal(DutyState.Busy, (await new EfFleetDutyStore(db).ReadAsync(captain, ct)).Snapshot.State);
                Assert.Equal(2, await db.Set<ReviewDecisionRecord>().CountAsync(x => x.DocumentId == replacementDocument, ct));
            }
            // A committed independent identity change is read freshly and never
            // treated as an active account, even if historical approvals remain.
            await using (var db = Open(cs))
            {
                var account = await db.Set<UserAccount>().SingleAsync(x => x.Id == captain, ct);
                account.Suspend();
                await db.SaveChangesAsync(ct);
            }
            await using (var db = Open(cs))
            await using (var tx = await Begin(db))
            {
                var source = new CaptainReviewStore(db, policy, clock);
                var evidence = (await source.CaptainAsync(captain, ct))!;
                Assert.False(evidence.AccountActive);
                Assert.False(evidence.Approved);
                Assert.Null(await source.VehicleAsync(captain, vehicle, ct));
                Assert.Equal(DutyState.Busy, (await new EfFleetDutyStore(db).ReadAsync(captain, ct)).Snapshot.State);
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
