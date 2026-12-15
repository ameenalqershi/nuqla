using Nuqla.Application.Identity;
using Nuqla.Domain.Wallets;

namespace Nuqla.Application.Wallets;

/// <summary>Trusted durable server-side evidence. Funding requires actual
/// reconciled external receipt; transfers require owned, unexpired approved
/// quote and recipient; hold/release require authorized lifecycle evidence.
/// This initial policy supports zero fees only, never fabricates provider success.</summary>
public sealed record ApprovedWalletPosting(WalletPostingKind Kind, Guid ReferenceId,
    Guid EvidenceId, Guid OwnerId, Guid? RecipientId, long AmountMinor,
    long FeeMinor, string Currency);

public interface IWalletPostingAuthority
{
    // Recheck/fence evidence within caller transaction, no external I/O or
    // nested commits. Return null if any required policy/evidence is absent.
    Task<ApprovedWalletPosting?> ReadApprovedAsync(AuthenticatedActor actor,
        WalletPostingKind kind, Guid referenceId, CancellationToken ct);
}
