namespace Nuqla.Domain.Authorization;

/// <summary>One pending sensitive change of a resource, waiting for a different
/// staff member. A newer proposal replaces it; approval removes it. The audit
/// trail keeps the history.</summary>
public sealed class ChangeProposal
{
    private ChangeProposal() { }
    public ChangeProposal(string kind, Guid resourceId)
    {
        if (string.IsNullOrWhiteSpace(kind) || resourceId == Guid.Empty) throw new ArgumentException("Resource required.");
        Kind = kind; ResourceId = resourceId;
    }
    public string Kind { get; private set; } = "";
    public Guid ResourceId { get; private set; }
    public Guid ProposalId { get; private set; }
    public long ResourceVersion { get; private set; }
    public Guid RequesterId { get; private set; }
    public string Digest { get; private set; } = "";
    public string Payload { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public void Propose(Guid requester, long version, string digest, string payload, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        if (requester == Guid.Empty || version < 1 || digest.Length != 64 || !digest.All(char.IsAsciiHexDigitLower) || payload.Length == 0 || expiresAt <= now)
            throw new ArgumentException("Complete proposal required.");
        ProposalId = Guid.NewGuid(); RequesterId = requester; ResourceVersion = version;
        Digest = digest; Payload = payload; CreatedAt = now; ExpiresAt = expiresAt;
    }

    public bool ApprovableBy(Guid approver, long version, string digest, DateTimeOffset now) =>
        approver != Guid.Empty && approver != RequesterId && version == ResourceVersion && digest == Digest &&
        CreatedAt <= now && now < ExpiresAt;
}
