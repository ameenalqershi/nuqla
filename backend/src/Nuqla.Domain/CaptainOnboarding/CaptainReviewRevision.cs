namespace Nuqla.Domain.CaptainOnboarding;

/// <summary>Monotonic captain-wide evidence revision. A new submission or changed
/// decision invalidates the explicit captain approval, even if all other documents
/// remain valid. The caller must authorize the separate approval and retain its audit.</summary>
public sealed class CaptainReviewRevision
{
    private CaptainReviewRevision() { }
    public CaptainReviewRevision(Guid captainId)
    {
        if (captainId == Guid.Empty) throw new ArgumentException("Captain required.");
        CaptainId = captainId;
    }
    public Guid CaptainId { get; private set; }
    public long Version { get; private set; } = 1;
    public Guid? ApprovedPolicyId { get; private set; }
    public long? ApprovedPolicyVersion { get; private set; }
    public Guid? ApprovalReviewerId { get; private set; }
    public Guid? ApprovalAuditId { get; private set; }
    public void Invalidate()
    {
        Version = checked(Version + 1);
        ApprovedPolicyId = null; ApprovedPolicyVersion = null;
        ApprovalReviewerId = null; ApprovalAuditId = null;
    }
    public void Approve(long expectedVersion, Guid policyId, long policyVersion, Guid reviewerId, Guid auditId)
    {
        if (Version != expectedVersion || ApprovedPolicyId is not null)
            throw new InvalidOperationException("Current unapproved revision required.");
        if (policyId == Guid.Empty || policyVersion < 1 || reviewerId == Guid.Empty ||
            reviewerId == CaptainId || auditId == Guid.Empty)
            throw new ArgumentException("Explicit policy and authorized distinct reviewer required.");
        Version = checked(Version + 1);
        ApprovedPolicyId = policyId; ApprovedPolicyVersion = policyVersion;
        ApprovalReviewerId = reviewerId; ApprovalAuditId = auditId;
    }
    public bool ApprovedFor(Guid policyId, long policyVersion) =>
        ApprovedPolicyId == policyId && ApprovedPolicyVersion == policyVersion &&
        ApprovalReviewerId is not null && ApprovalAuditId is not null;
}
