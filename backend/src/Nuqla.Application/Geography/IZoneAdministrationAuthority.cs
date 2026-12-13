using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Geography;

/// <summary>ID-02/ADM-02 adapter must use durable live session, resource scope,
/// enabled approved city catalog, exact single-use approval and atomic audit.
/// No default authority, wildcard city or synthetic approval is permitted.</summary>
public interface IZoneAdministrationAuthority
{
    Task<ZoneAdministrationScope?> ReadScopeAsync(AuthenticatedActor actor, string operation, CancellationToken ct);

    /// <summary>Under the caller's geography:zones READ COMMITTED transaction,
    /// consume an unexpired independently approved proposal for the exact
    /// canonical command digest and expected version, validate both old/new
    /// city scopes, and stage immutable audit with the exact before/after rows.
    /// Never commit independently. Null means denied/missing approval.
    /// For create the generated ID is audit data, not part of proposal digest.
    /// Implementations must not acquire earlier-ranked cross-module locks here.</summary>
    Task<ZoneApprovalReceipt?> StageApprovedChangeAsync(AuthenticatedActor actor,
        ZoneAdministrationChange change, CancellationToken ct);
}
public sealed record ZoneAdministrationScope(long Revision, IReadOnlyList<Guid> CityIds);
public sealed record ZoneAdministrationChange(string Operation, string Digest, Zone? Before, Zone After);
public sealed record ZoneApprovalReceipt(Guid ProposalId, Guid RequesterId, Guid ApproverId,
    string Digest, DateTimeOffset ExpiresAt, Guid AuditId);
