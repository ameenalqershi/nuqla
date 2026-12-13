using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Pricing;

public sealed record PricingChange(string Digest, PricingRule Before, PricingRule After);
public sealed record PricingApprovalReceipt(Guid ProposalId, Guid AuditId, Guid RequesterId,
    Guid ApproverId, string Digest, DateTimeOffset ExpiresAt);

/// <summary>Actual ID-02/ADM-02 authority must check live session, resource scope,
/// consume an exact independently approved proposal once, and stage durable audit
/// in the same caller transaction. No default approval or separate commit.</summary>
public interface IPricingAdministrationAuthority
{
    Task<bool> CanAccessAsync(AuthenticatedActor actor, Guid tariffId, CancellationToken ct);
    Task<PricingApprovalReceipt?> StageApprovedChangeAsync(AuthenticatedActor actor,
        PricingChange change, CancellationToken ct);
}
