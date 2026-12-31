using Nuqla.Domain.Common;

namespace Nuqla.Domain.CaptainOnboarding;

public enum DocumentReviewState { Pending, Approved, Rejected, Revoked }

/// <summary>One immutable verified-file submission. The application must obtain
/// the file identity/expiry from private storage verification and authorize every
/// decision against ID-02; this aggregate alone never establishes that authority.
/// Vehicle documents are bound to the exact details revision.</summary>
public sealed class DocumentReview
{
    private DocumentReview() { }
    public Guid Id { get; private set; }
    public Guid CaptainId { get; private set; }
    public Guid? VehicleId { get; private set; }
    public long? DetailsVersion { get; private set; }
    public string Kind { get; private set; } = "";
    public Guid VerifiedFileId { get; private set; }
    public DateTimeOffset SubmittedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DocumentReviewState State { get; private set; }
    public long Version { get; private set; }
    public Guid? ReviewerId { get; private set; }
    public Guid? AuditId { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? Reason { get; private set; }
    public string? ReuploadInstructions { get; private set; }

    public DocumentReview(Guid id, Guid captainId, Guid? vehicleId, long? detailsVersion,
        string kind, Guid verifiedFileId, DateTimeOffset submittedAt, DateTimeOffset expiresAt)
    {
        if (id == Guid.Empty || captainId == Guid.Empty || verifiedFileId == Guid.Empty ||
            vehicleId == Guid.Empty || (vehicleId.HasValue != detailsVersion.HasValue) ||
            detailsVersion is <= 0)
            throw new ArgumentException("Invalid review identities or vehicle revision.");
        if (string.IsNullOrWhiteSpace(kind) || kind.Length > 128 || kind != kind.Trim())
            throw new ArgumentException("An exact configured document kind is required.", nameof(kind));
        submittedAt = Persisted(submittedAt);
        expiresAt = Persisted(expiresAt);
        if (expiresAt <= submittedAt) throw new ArgumentException("Document expiry must follow submission.");
        Id = id; CaptainId = captainId; VehicleId = vehicleId; DetailsVersion = detailsVersion;
        Kind = kind; VerifiedFileId = verifiedFileId; SubmittedAt = submittedAt; ExpiresAt = expiresAt;
        State = DocumentReviewState.Pending; Version = 1;
    }

    public bool IsApprovedFor(Guid captainId, Guid? vehicleId, long? detailsVersion, DateTimeOffset now) =>
        State == DocumentReviewState.Approved && CaptainId == captainId && VehicleId == vehicleId &&
        DetailsVersion == detailsVersion && Version > 1 && DecidedAt is { } decided &&
        decided <= Persisted(now) && Persisted(now) < ExpiresAt;

    public void Decide(long expectedVersion, bool approve, Guid reviewerId, Guid auditId,
        DateTimeOffset at, string? reason = null, string? reuploadInstructions = null)
    {
        RequireDecision(expectedVersion, reviewerId, auditId, ref at);
        if (State != DocumentReviewState.Pending) throw new InvalidOperationException("Review is not pending.");
        if (approve && at >= ExpiresAt) throw new InvalidOperationException("Expired document.");
        if (!approve) RequireReason(reason);
        else if (reason is not null || reuploadInstructions is not null)
            throw new ArgumentException("Approval cannot carry a rejection reason or instructions.");
        if (reuploadInstructions is not null) RequireReason(reuploadInstructions);
        Apply(approve ? DocumentReviewState.Approved : DocumentReviewState.Rejected, reviewerId, auditId, at, reason);
        ReuploadInstructions = reuploadInstructions;
    }

    public void Revoke(long expectedVersion, Guid reviewerId, Guid auditId, DateTimeOffset at, string reason)
    {
        RequireDecision(expectedVersion, reviewerId, auditId, ref at);
        if (State != DocumentReviewState.Approved) throw new InvalidOperationException("Review is not approved.");
        RequireReason(reason);
        Apply(DocumentReviewState.Revoked, reviewerId, auditId, at, reason);
    }

    private void RequireDecision(long expectedVersion, Guid reviewerId, Guid auditId, ref DateTimeOffset at)
    {
        if (expectedVersion != Version) throw new InvalidOperationException("Stale document version.");
        if (reviewerId == Guid.Empty || reviewerId == CaptainId || auditId == Guid.Empty || auditId == AuditId)
            throw new ArgumentException("Distinct reviewer and new authorization audit evidence required.");
        at = Persisted(at);
        if (at < SubmittedAt || (DecidedAt is { } previous && at < previous))
            throw new ArgumentException("Decision timestamp is stale.");
    }

    private static void RequireReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500 || reason != reason.Trim() || !StoredText.Fits(reason))
            throw new ArgumentException("A nonblank bounded reason is required.", nameof(reason));
    }

    private void Apply(DocumentReviewState state, Guid reviewerId, Guid auditId, DateTimeOffset at, string? reason)
    {
        var version = checked(Version + 1);
        State = state; ReviewerId = reviewerId; AuditId = auditId; DecidedAt = at;
        Reason = reason; Version = version;
    }

    // PostgreSQL stores microseconds; truncate rather than extending a deadline.
    private static DateTimeOffset Persisted(DateTimeOffset value)
    {
        var ticks = value.UtcTicks;
        return new DateTimeOffset(ticks - ticks % 10, TimeSpan.Zero);
    }
}
