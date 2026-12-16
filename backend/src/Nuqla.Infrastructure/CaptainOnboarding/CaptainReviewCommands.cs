using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Infrastructure.CaptainOnboarding;

/// <summary>Internal bounded command composition, not an activated route.
/// Persist only opaque IDs in replay records. The caller must project current
/// authorized response data separately. No rejection/captain decision semantics
/// not already implemented by the participant are introduced here.</summary>
public sealed class CaptainReviewCommands(IIdempotentCommand commands,
    AuthorizedCaptainReviewParticipant participant, ICaptainCommandAccess access)
{
    // Internal receipts are GUIDs, not canonical API response DTOs. Never share
    // replay records with a future public command that has a different contract.
    public const string SubmitOperation = "captain.document.submit.internal.v1";
    public const string DocumentApprovalOperation = "captain.document.approve.internal.v1";
    public const string CaptainApprovalOperation = "captain.approve.internal.v1";

    public async Task<Guid> SubmitAsync(AuthenticatedActor actor, DocumentInput request, string key,
        CancellationToken ct)
    {
        Require(actor, "captain", null);
        if (request.UploadId == Guid.Empty || string.IsNullOrWhiteSpace(request.Kind) ||
            request.Kind.Length > 128 || request.Kind != request.Kind.Trim() || request.Kind.Any(char.IsControl))
            throw Invalid();
        if (!await access.CanSubmitAsync(actor, request.UploadId, ct)) throw AppFault.Forbidden();
        var id = await commands.ExecuteAsync(actor.Id, SubmitOperation, key, request,
            FleetTransaction.LockKey, async () =>
            {
                var document = await participant.StageSubmissionAsync(actor, Guid.NewGuid(), request, ct);
                return document.Id;
            }, ct);
        if (!await access.CanSubmitAsync(actor, request.UploadId, ct)) throw AppFault.Forbidden();
        return id;
    }

    // Internal revocation still requires separate approved contract/policy handling.
    public async Task<Guid> ApproveDocumentAsync(AuthenticatedActor actor, Guid documentId,
        long version, string key, CancellationToken ct)
    {
        Require(actor, "control", "cap-01.reviewDocument");
        if (documentId == Guid.Empty || version < 1) throw Invalid();
        if (!await access.CanReviewDocumentAsync(actor, documentId, ct)) throw AppFault.Forbidden();
        var id = await commands.ExecuteAsync(actor.Id, DocumentApprovalOperation, key,
            new { DocumentId = documentId, Version = version, Decision = "approve" }, FleetTransaction.LockKey,
            async () =>
            {
                await participant.StageDocumentDecisionAsync(actor, documentId, version, "approve", null, ct);
                return documentId;
            }, ct);
        if (!await access.CanReviewDocumentAsync(actor, documentId, ct)) throw AppFault.Forbidden();
        return id;
    }

    public const string DocumentRejectionOperation = "captain.document.reject.internal.v1";

    public async Task<Guid> RejectDocumentAsync(AuthenticatedActor actor, Guid documentId, long version,
        string reason, string? reuploadInstructions, string key, CancellationToken ct)
    {
        Require(actor, "control", "cap-01.reviewDocument");
        if (documentId == Guid.Empty || version < 1) throw Invalid();
        if (!await access.CanReviewDocumentAsync(actor, documentId, ct)) throw AppFault.Forbidden();
        var id = await commands.ExecuteAsync(actor.Id, DocumentRejectionOperation, key,
            new { DocumentId = documentId, Version = version, Reason = reason, Instructions = reuploadInstructions },
            FleetTransaction.LockKey, async () =>
            {
                await participant.StageDocumentDecisionAsync(actor, documentId, version, "reject", reason, ct, reuploadInstructions);
                return documentId;
            }, ct);
        if (!await access.CanReviewDocumentAsync(actor, documentId, ct)) throw AppFault.Forbidden();
        return id;
    }

    /// <summary>The expected review revision is resolved inside the fleet transaction,
    /// so an exact replay never depends on the captain's current state.</summary>
    public async Task<Guid> ApproveCaptainAsync(AuthenticatedActor actor, Guid captainId, long projectionVersion,
        Func<Task<long>> resolveReviewVersion, string key, CancellationToken ct)
    {
        Require(actor, "control", "cap-01.reviewCaptain");
        if (captainId == Guid.Empty || projectionVersion < 1) throw Invalid();
        if (captainId == actor.Id || !await access.CanReviewCaptainAsync(actor, captainId, ct)) throw AppFault.Forbidden();
        var id = await commands.ExecuteAsync(actor.Id, "reviewCaptain", key,
            new { CaptainId = captainId, Version = projectionVersion, Decision = "approve" }, FleetTransaction.LockKey,
            async () =>
            {
                await participant.StageCaptainApprovalAsync(actor, captainId, await resolveReviewVersion(), ct);
                return captainId;
            }, ct);
        if (!await access.CanReviewCaptainAsync(actor, captainId, ct)) throw AppFault.Forbidden();
        return id;
    }

    public async Task<Guid> ApproveCaptainAsync(AuthenticatedActor actor, Guid captainId,
        long version, string key, CancellationToken ct)
    {
        Require(actor, "control", "cap-01.reviewCaptain");
        if (captainId == Guid.Empty || version < 1) throw Invalid();
        if (captainId == actor.Id) throw AppFault.Forbidden();
        if (!await access.CanReviewCaptainAsync(actor, captainId, ct)) throw AppFault.Forbidden();
        var id = await commands.ExecuteAsync(actor.Id, CaptainApprovalOperation, key,
            new { CaptainId = captainId, Version = version, Decision = "approve" }, FleetTransaction.LockKey,
            async () =>
            {
                await participant.StageCaptainApprovalAsync(actor, captainId, version, ct);
                return captainId;
            }, ct);
        if (!await access.CanReviewCaptainAsync(actor, captainId, ct)) throw AppFault.Forbidden();
        return id;
    }

    private static void Require(AuthenticatedActor actor, string role, string? permission)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != role ||
            (permission is not null && !actor.Permissions.Contains(permission, StringComparer.Ordinal)))
            throw AppFault.Forbidden();
    }

    private static AppFault Invalid() => AppFault.Invalid("بيانات أمر المراجعة غير صالحة");
}
