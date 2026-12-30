using Nuqla.Domain.Common;

namespace Nuqla.Domain.CaptainOnboarding;

/// <summary>Append-only reference to an externally authorized decision and its
/// resulting aggregate revision. Does not replace the actual ID-02 audit authority.</summary>
public sealed class ReviewDecisionRecord
{
    private ReviewDecisionRecord() { }
    public ReviewDecisionRecord(Guid auditId, Guid captainId, Guid? documentId,
        long reviewVersion, Guid reviewerId, string decision, string? reason, DateTimeOffset at)
    {
        if (auditId == Guid.Empty || captainId == Guid.Empty || documentId == Guid.Empty ||
            reviewerId == Guid.Empty || reviewerId == captainId || reviewVersion < 2 ||
            decision is not ("approve" or "reject" or "revoke" or "approveCaptain") ||
            (documentId is null) != (decision == "approveCaptain") ||
            ((decision is "reject" or "revoke") != !string.IsNullOrWhiteSpace(reason)) ||
            (reason is not null && (reason.Length > 500 || reason != reason.Trim() || !StoredText.Fits(reason))))
            throw new ArgumentException("Invalid review audit evidence.");
        AuditId = auditId; CaptainId = captainId; DocumentId = documentId;
        ReviewVersion = reviewVersion; ReviewerId = reviewerId; Decision = decision;
        Reason = reason; At = new DateTimeOffset(at.UtcTicks - at.UtcTicks % 10, TimeSpan.Zero);
    }

    public Guid AuditId { get; private set; }
    public Guid CaptainId { get; private set; }
    public Guid? DocumentId { get; private set; }
    public long ReviewVersion { get; private set; }
    public Guid ReviewerId { get; private set; }
    public string Decision { get; private set; } = "";
    public string? Reason { get; private set; }
    public DateTimeOffset At { get; private set; }
}
