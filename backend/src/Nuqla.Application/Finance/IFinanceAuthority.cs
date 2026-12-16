using Nuqla.Application.Identity;
using Nuqla.Domain.Finance;

namespace Nuqla.Application.Finance;

/// <summary>Explicit, independently reconciled finality certificate. Only
/// final non-reversible external fare collections without adjustments or
/// outstanding refunds are supported by this bounded policy.</summary>
public sealed record ApprovedEarning(Guid PaymentId,Guid EvidenceId,Guid PolicyId,
    Guid ProviderId,long CollectedMinor,bool FinalAndNonReversible,string Currency);
public sealed record ApprovedWithdrawal(Guid ReferenceId,Guid EvidenceId,Guid CaptainId,
    Guid PayoutMethodId,long AmountMinor,long FeeMinor,string Currency);
public sealed record ApprovedPayoutTransition(Guid WithdrawalId,long Version,Guid EvidenceId,
    WithdrawalStatus Status,Guid PayoutMethodId,long AmountMinor,long FeeMinor,string Currency);

/// <summary>Server authority must verify scoped permissions, owner and immutable
/// evidence in caller transaction. Processing/success/failure require verified
/// dispatch/outcome, not a user assertion. A failure must be final and prove
/// no payout occurred; uncertainty must remain Processing. No default adapter.</summary>
public interface IFinanceAuthority
{
    Task<ApprovedEarning?> ReadEarningAsync(AuthenticatedActor actor,Guid paymentId,CancellationToken ct);
    Task<ApprovedWithdrawal?> ReadWithdrawalAsync(AuthenticatedActor actor,Guid reference,CancellationToken ct);
    Task<ApprovedPayoutTransition?> ReadTransitionAsync(AuthenticatedActor actor,Guid withdrawalId,
        long version,WithdrawalStatus next,CancellationToken ct);
}
