using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Infrastructure.Fleet;

namespace Nuqla.Infrastructure.CaptainOnboarding;

/// <summary>Bounded command participant, not an HTTP endpoint. Caller owns
/// idempotency, fleet:eligibility transaction and rollback on every failure.
/// Actual private-file and ID-02 authorities must be provided; no default adapters.</summary>
public sealed class AuthorizedCaptainReviewParticipant(DbContext db, DocumentRequirements policy,
    TimeProvider clock, ICaptainDocumentAuthority files, ICaptainReviewDecisionAuthority decisions)
{
    public async Task<DocumentReview> StageSubmissionAsync(AuthenticatedActor actor, Guid documentId,
        DocumentInput request, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "captain")
            throw AppFault.Forbidden();
        if (documentId == Guid.Empty || request.UploadId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.Kind) || request.Kind.Length > 128 ||
            request.Kind != request.Kind.Trim() || request.Kind.Any(char.IsControl))
            throw AppFault.Invalid("بيانات الوثيقة غير صالحة");
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        var evidence = await files.ReadVerifiedAsync(actor, request, ct);
        if (evidence is null || evidence.CaptainId != actor.Id || evidence.UploadId != request.UploadId)
            throw AppFault.Missing();
        var now = clock.GetUtcNow();
        var kinds = evidence.VehicleId.HasValue ? policy.VehicleKinds : policy.CaptainKinds;
        if (evidence.VerifiedFileId == Guid.Empty || evidence.Kind != request.Kind ||
            evidence.PolicyId != policy.Id || evidence.PolicyVersion != policy.Version ||
            !kinds.Contains(evidence.Kind, StringComparer.Ordinal) || evidence.ExpiresAt <= now ||
            evidence.VehicleId == Guid.Empty || evidence.VehicleId.HasValue != evidence.DetailsVersion.HasValue ||
            evidence.DetailsVersion is <= 0)
            throw Conflict();
        // The declared expiry has no effect until a reviewer who opened the file approves it.
        if (request.ExpiresAt is { } supplied && supplied != evidence.ExpiresAt)
            throw Conflict();
        if (await db.Set<DocumentReview>().AnyAsync(x => x.VerifiedFileId == evidence.VerifiedFileId, ct))
            throw Conflict();
        var document = new DocumentReview(documentId, actor.Id, evidence.VehicleId, evidence.DetailsVersion,
            evidence.Kind, evidence.VerifiedFileId, now, evidence.ExpiresAt);
        await new CaptainReviewDutyParticipant(db, policy, clock).StageSubmissionAsync(document, ct);
        return document;
    }

    // "revoke" is internal only; canonical reviewDocument accepts approve/reject.
    public async Task StageDocumentDecisionAsync(AuthenticatedActor actor, Guid documentId, long version,
        string decision, string? reason, CancellationToken ct, string? reuploadInstructions = null)
    {
        RequireControl(actor, "cap-01.reviewDocument");
        if (documentId == Guid.Empty || version < 1 || decision is not ("approve" or "reject" or "revoke") ||
            (decision == "approve" ? reason is not null : string.IsNullOrWhiteSpace(reason)) ||
            (reason is not null && (reason.Length > 500 || reason != reason.Trim())) ||
            (reuploadInstructions is not null && (decision != "reject" || reuploadInstructions.Length > 500 ||
                string.IsNullOrWhiteSpace(reuploadInstructions) || reuploadInstructions != reuploadInstructions.Trim())))
            throw AppFault.Invalid("بيانات قرار الوثيقة غير صالحة");
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        if (!await decisions.CanAccessDocumentAsync(actor, documentId, ct)) throw AppFault.Forbidden();
        var document = await db.Set<DocumentReview>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == documentId, ct)
            ?? throw AppFault.Missing();
        if (document.Version != version) throw AppFault.Version();
        if (document.CaptainId == actor.Id) throw AppFault.Forbidden();
        if (decision == "revoke" ? document.State != DocumentReviewState.Approved :
            document.State != DocumentReviewState.Pending) throw Conflict();
        if (decision == "approve" && document.ExpiresAt <= clock.GetUtcNow()) throw Conflict();
        var facts = new CaptainDocumentDecisionFacts(document.CaptainId, document.Id, document.Version,
            document.VerifiedFileId, document.Kind, document.VehicleId, document.DetailsVersion,
            document.ExpiresAt, decision, reason, policy.Id, policy.Version);
        var audit = await decisions.AuthorizeDocumentAndStageAuditAsync(actor, facts, ct);
        if (audit is not { } id || id == Guid.Empty) throw AppFault.Forbidden();
        await new CaptainReviewDutyParticipant(db, policy, clock).StageDecisionAsync(
            document.CaptainId, document.Id, version, decision == "approve", decision == "revoke",
            actor.Id, id, reason, ct, reuploadInstructions);
    }

    public async Task StageCaptainApprovalAsync(AuthenticatedActor actor, Guid captainId, long version,
        CancellationToken ct)
    {
        RequireControl(actor, "cap-01.reviewCaptain");
        if (captainId == Guid.Empty || version < 1) throw AppFault.Invalid("بيانات اعتماد الكابتن غير صالحة");
        if (captainId == actor.Id) throw AppFault.Forbidden();
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        if (!await decisions.CanAccessCaptainAsync(actor, captainId, ct)) throw AppFault.Forbidden();
        var store = new CaptainReviewStore(db, policy, clock);
        var evidence = await store.CaptainAsync(captainId, ct) ?? throw AppFault.Missing();
        if (evidence.ReviewVersion != version) throw AppFault.Version();
        if (!evidence.AccountActive || evidence.Approved || evidence.ValidUntil is not { } until ||
            until <= clock.GetUtcNow()) throw Conflict();
        var audit = await decisions.AuthorizeCaptainAndStageAuditAsync(actor,
            new CaptainApprovalFacts(captainId, version, until, policy.Id, policy.Version), ct);
        if (audit is not { } id || id == Guid.Empty) throw AppFault.Forbidden();
        await store.StageCaptainApprovalAsync(captainId, version, actor.Id, id, ct);
        await db.SaveChangesAsync(ct);
    }

    private static void RequireControl(AuthenticatedActor actor, string permission)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains(permission, StringComparer.Ordinal)) throw AppFault.Forbidden();
    }

    private static AppFault Conflict() => new(409, "state_conflict", "أدلة المراجعة غير صالحة");
}
