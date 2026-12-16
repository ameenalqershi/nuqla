using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Metadata;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Fleet;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Fleet;

namespace Nuqla.Infrastructure.CaptainOnboarding;

/// <summary>Internal persistence participant, never a public authorization boundary.
/// Caller holds fleet:eligibility in a READ COMMITTED transaction, verifies private
/// file evidence and ID-02 decision/audit authority, and owns commit/rollback.
/// Flush staged changes before another mutation or evidence read in the same transaction.
/// No production DI registration or default policy.</summary>
public sealed class CaptainReviewStore(DbContext db, DocumentRequirements policy, TimeProvider clock)
    : IFleetReviewEvidenceSource
{
    private async Task RequireAsync(CancellationToken ct)
    {
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        if (db.ChangeTracker.Entries().Any(e =>
            e.Entity is DocumentReview or CaptainReviewRevision or ReviewDecisionRecord or UserAccount or RegisteredVehicle &&
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Flush staged review, identity and vehicle changes before reading evidence.");
    }

    // Fleet's cooperative advisory lock cannot fence a concurrent identity writer
    // that does not take it. Hold a PostgreSQL SHARE row lock on the actual account
    // until the caller's transaction ends. Writers that also need fleet eligibility
    // must acquire fleet:eligibility before changing the account (not the reverse).
    private async Task<UserAccount?> Account(Guid captain, CancellationToken ct)
    {
        if (captain == Guid.Empty) return null;
        var entity = db.Model.FindEntityType(typeof(UserAccount))
            ?? throw new InvalidOperationException("Account mapping is missing.");
        var table = entity.GetTableName() ?? throw new InvalidOperationException("Account table is missing.");
        var schema = entity.GetSchema();
        var store = StoreObjectIdentifier.Table(table, schema);
        var property = entity.FindProperty(nameof(UserAccount.Id))?.GetColumnName(store)
            ?? throw new InvalidOperationException("Account identity mapping is missing.");
        var sql = db.GetService<ISqlGenerationHelper>();
        // Identifiers are from the trusted EF model; the caller ID is parameterized.
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = "SELECT " + sql.DelimitIdentifier(property) + " FROM " +
            sql.DelimitIdentifier(table, schema) + " WHERE " + sql.DelimitIdentifier(property) +
            " = @captain_id FOR SHARE";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "captain_id";
        parameter.Value = captain;
        command.Parameters.Add(parameter);
        if (db.Database.GetCommandTimeout() is { } timeout) command.CommandTimeout = timeout;
        if (await command.ExecuteScalarAsync(ct) is null) return null;
        return await db.Set<UserAccount>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == captain && x.Role == "captain", ct);
    }

    private Task<RegisteredVehicle?> Vehicle(Guid captain, Guid vehicle, CancellationToken ct) =>
        db.Set<RegisteredVehicle>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == vehicle && x.CaptainId == captain, ct);

    private IQueryable<DocumentReview> Scope(Guid captain, Guid? vehicle, long? details, string kind) =>
        db.Set<DocumentReview>().Where(x => x.CaptainId == captain && x.VehicleId == vehicle &&
            x.DetailsVersion == details && x.Kind == kind);

    private async Task<DateTimeOffset?> ValidUntil(Guid captain, Guid? vehicle, long? details,
        IReadOnlyList<string> kinds, DateTimeOffset now, CancellationToken ct)
    {
        DateTimeOffset? until = null;
        foreach (var kind in kinds)
        {
            var latest = await Scope(captain, vehicle, details, kind).AsNoTracking()
                .OrderByDescending(x => x.SubmittedAt).FirstOrDefaultAsync(ct);
            if (latest is null || !latest.IsApprovedFor(captain, vehicle, details, now)) return null;
            if (until is null || latest.ExpiresAt < until) until = latest.ExpiresAt;
        }
        return until;
    }

    public async Task<CaptainReviewEvidence?> CaptainAsync(Guid captainId, CancellationToken ct)
    {
        await RequireAsync(ct);
        var account = await Account(captainId, ct);
        var revision = await db.Set<CaptainReviewRevision>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaptainId == captainId, ct);
        if (account is null || revision is null) return null;
        var until = await ValidUntil(captainId, null, null, policy.CaptainKinds, clock.GetUtcNow(), ct);
        return new(captainId, account.Status == "active",
            account.Status == "active" && revision.ApprovedFor(policy.Id, policy.Version) && until.HasValue,
            until, revision.Version);
    }

    public async Task<VehicleReviewEvidence?> VehicleAsync(Guid captainId, Guid vehicleId, CancellationToken ct)
    {
        await RequireAsync(ct);
        var account = await Account(captainId, ct);
        var vehicle = await Vehicle(captainId, vehicleId, ct);
        var revision = await db.Set<CaptainReviewRevision>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaptainId == captainId, ct);
        if (account?.Status != "active" || vehicle is null || revision is null) return null;
        var until = await ValidUntil(captainId, vehicleId, vehicle.DetailsVersion, policy.VehicleKinds, clock.GetUtcNow(), ct);
        return new(captainId, vehicleId, vehicle.DetailsVersion, until.HasValue,
            until ?? DateTimeOffset.UnixEpoch, revision.Version);
    }

    public async Task StageSubmissionAsync(DocumentReview document, CancellationToken ct)
    {
        await RequireAsync(ct);
        if (document.State != DocumentReviewState.Pending || document.Version != 1 ||
            (await Account(document.CaptainId, ct))?.Status != "active")
            throw new InvalidOperationException("Active captain and new verified submission required.");
        var kinds = document.VehicleId.HasValue ? policy.VehicleKinds : policy.CaptainKinds;
        if (!kinds.Contains(document.Kind, StringComparer.Ordinal))
            throw new InvalidOperationException("Document kind is not required by current policy.");
        if (document.VehicleId is Guid vehicleId &&
            (await Vehicle(document.CaptainId, vehicleId, ct))?.DetailsVersion != document.DetailsVersion)
            throw new InvalidOperationException("Current owned vehicle revision required.");
        var now = clock.GetUtcNow();
        if (document.SubmittedAt > now || document.ExpiresAt <= now)
            throw new InvalidOperationException("Current document required.");
        if (await Scope(document.CaptainId, document.VehicleId, document.DetailsVersion, document.Kind)
            .AnyAsync(x => x.SubmittedAt >= document.SubmittedAt, ct))
            throw new InvalidOperationException("Submission must supersede current evidence.");
        var revision = await db.Set<CaptainReviewRevision>().FindAsync([document.CaptainId], ct);
        if (revision is null)
        {
            revision = new CaptainReviewRevision(document.CaptainId);
            db.Add(revision);
        }
        revision.Invalidate();
        db.Add(document);
    }

    public async Task StageDecisionAsync(Guid captainId, Guid documentId, long expectedVersion,
        bool approve, bool revoke, Guid reviewerId, Guid auditId, string? reason, CancellationToken ct,
        string? reuploadInstructions = null)
    {
        await RequireAsync(ct);
        var document = await db.Set<DocumentReview>().SingleOrDefaultAsync(x => x.Id == documentId && x.CaptainId == captainId, ct)
            ?? throw new InvalidOperationException("Document not found.");
        if (approve && revoke) throw new ArgumentException("Conflicting decision.");
        if (!revoke && (await Account(captainId, ct))?.Status != "active")
            throw new InvalidOperationException("Active captain required.");
        if (await Scope(captainId, document.VehicleId, document.DetailsVersion, document.Kind)
            .AnyAsync(x => x.SubmittedAt > document.SubmittedAt, ct))
            throw new InvalidOperationException("Superseded document.");
        if (approve && document.VehicleId is Guid vehicleId &&
            (await Vehicle(captainId, vehicleId, ct))?.DetailsVersion != document.DetailsVersion)
            throw new InvalidOperationException("Vehicle revision changed.");
        var revision = await db.Set<CaptainReviewRevision>().FindAsync([captainId], ct)
            ?? throw new InvalidOperationException("Review revision missing.");
        await RequireUnusedAuditAsync(auditId, ct);
        var at = clock.GetUtcNow();
        if (revoke) document.Revoke(expectedVersion, reviewerId, auditId, at, reason ?? "");
        else document.Decide(expectedVersion, approve, reviewerId, auditId, at, reason, reuploadInstructions);
        revision.Invalidate();
        db.Add(new ReviewDecisionRecord(auditId, captainId, documentId, revision.Version, reviewerId,
            revoke ? "revoke" : approve ? "approve" : "reject", reason, at));
    }

    private async Task RequireUnusedAuditAsync(Guid auditId, CancellationToken ct)
    {
        if (auditId == Guid.Empty || await db.Set<ReviewDecisionRecord>().AnyAsync(x => x.AuditId == auditId, ct))
            throw new InvalidOperationException("New authorization audit reference required.");
    }

    public async Task StageCaptainApprovalAsync(Guid captainId, long expectedVersion, Guid reviewerId, Guid auditId,
        CancellationToken ct)
    {
        await RequireAsync(ct);
        if ((await Account(captainId, ct))?.Status != "active" ||
            await ValidUntil(captainId, null, null, policy.CaptainKinds, clock.GetUtcNow(), ct) is null)
            throw new InvalidOperationException("Current approved captain documents required.");
        var revision = await db.Set<CaptainReviewRevision>().FindAsync([captainId], ct)
            ?? throw new InvalidOperationException("Review revision missing.");
        await RequireUnusedAuditAsync(auditId, ct);
        revision.Approve(expectedVersion, policy.Id, policy.Version, reviewerId, auditId);
        db.Add(new ReviewDecisionRecord(auditId, captainId, null, revision.Version, reviewerId,
            "approveCaptain", null, clock.GetUtcNow()));
    }
}
