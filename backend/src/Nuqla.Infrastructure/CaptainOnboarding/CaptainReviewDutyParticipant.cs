using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Fleet;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Infrastructure.Fleet;

namespace Nuqla.Infrastructure.CaptainOnboarding;

/// <summary>Internal caller-owned transaction participant. The trusted caller must
/// validate private uploads, current ID-02 authorization, audit and approved policy.
/// It must roll back on every failure. Do not expose raw store mutation as a route.
/// Flush review and history before real fleet reconciliation; never commit here.</summary>
public sealed class CaptainReviewDutyParticipant
{
    private readonly DbContext db;
    private readonly CaptainReviewStore reviews;
    private readonly FleetDispatchService dispatch;

    public CaptainReviewDutyParticipant(DbContext db, DocumentRequirements policy, TimeProvider clock)
    {
        this.db = db;
        reviews = new CaptainReviewStore(db, policy, clock);
        var catalog = new EfFleetCatalogStore(db);
        var duties = new EfFleetDutyStore(db);
        dispatch = new FleetDispatchService(catalog, duties,
            new CatalogEligibilitySource(catalog, new ReviewedFleetApprovalAuthority(reviews, clock)), clock);
    }

    public async Task<bool> StageSubmissionAsync(DocumentReview document, CancellationToken ct)
    {
        await reviews.StageSubmissionAsync(document, ct);
        return await ReconcileAsync(document.CaptainId, ct);
    }

    public async Task<bool> StageDecisionAsync(Guid captainId, Guid documentId, long expectedVersion,
        bool approve, bool revoke, Guid reviewerId, Guid auditId, string? reason, CancellationToken ct,
        string? reuploadInstructions = null)
    {
        await reviews.StageDecisionAsync(captainId, documentId, expectedVersion, approve, revoke, reviewerId, auditId, reason, ct, reuploadInstructions);
        return await ReconcileAsync(captainId, ct);
    }

    private async Task<bool> ReconcileAsync(Guid captainId, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        var changed = await dispatch.StageEligibilityRevocationAsync(captainId, ct);
        await db.SaveChangesAsync(ct);
        return changed;
    }
}
