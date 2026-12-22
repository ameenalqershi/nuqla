using Nuqla.Application.Common;
using Nuqla.Domain.Promotions;

namespace Nuqla.Application.Promotions;

public sealed record ReferralRiderFacts(Guid RiderId, DateTimeOffset RegisteredAt, bool Active);

/// <summary>Authoritative rider identity source including a newly staged signup in the same transaction.</summary>
public interface IReferralIdentitySource
{
    Task<ReferralRiderFacts?> ReadRiderAsync(Guid riderId, CancellationToken ct);
}

public interface IReferralAttributionRepository
{
    // All operations participate in caller signup transaction; lock before reading.
    Task LockAsync(CancellationToken ct);
    Task<ReferralProfile?> FindByCodeAsync(string code, CancellationToken ct);
    Task<ReferralAttribution?> FindAttributionAsync(Guid referredId, CancellationToken ct);
    Task StageAttributionAsync(ReferralAttribution attribution, CancellationToken ct);
}

/// <summary>Internal signup participant; no public referral claim route or reward payment.</summary>
public sealed class ReferralSignupParticipant(IReferralAttributionRepository repository,
    IReferralIdentitySource identities, TimeProvider clock, TimeSpan attributionWindow)
{
    public async Task<ReferralAttribution> AttributeAsync(Guid newRiderId, string code, CancellationToken ct)
    {
        if (newRiderId == Guid.Empty || string.IsNullOrWhiteSpace(code) || code.Trim().Length > 128)
            throw AppFault.Invalid("بيانات الإحالة غير صحيحة");
        await repository.LockAsync(ct);
        var profile = await repository.FindByCodeAsync(code.Trim().ToUpperInvariant(), ct) ?? throw AppFault.Missing();
        if (profile.OwnerId == newRiderId) throw Conflict();
        var existing = await repository.FindAttributionAsync(newRiderId, ct);
        if (existing is not null)
        {
            if (existing.ReferrerId != profile.OwnerId) throw Conflict();
            return existing;
        }
        var referred = await identities.ReadRiderAsync(newRiderId, ct);
        var referrer = await identities.ReadRiderAsync(profile.OwnerId, ct);
        if (referred is null || referrer is null || !referred.Active || !referrer.Active ||
            referred.RiderId != newRiderId || referrer.RiderId != profile.OwnerId)
            throw Conflict();
        // Prevent cycles: an inviter must have been registered before the referred rider.
        if (referrer.RegisteredAt >= referred.RegisteredAt) throw Conflict();
        ReferralAttribution attribution;
        try
        {
            attribution = ReferralAttribution.Create(profile.OwnerId, newRiderId, referred.RegisteredAt,
                clock.GetUtcNow(), attributionWindow);
        }
        catch (InvalidOperationException) { throw Conflict(); }
        await repository.StageAttributionAsync(attribution, ct);
        return attribution;
    }

    private static AppFault Conflict() => new(409, "state_conflict", "الإحالة غير مؤهلة أو مسجلة مسبقًا");
}

public sealed record IncentiveAssignment(Guid CampaignId, Guid CaptainId, string? Tier);
public sealed record IncentiveSettlement(Guid CampaignId, Guid CaptainId, Guid LedgerEntryId,
    long AmountMinor, DateTimeOffset SettledAt);

/// <summary>Authoritative completed trips, read from the same transaction for settlement.
/// </summary>
public interface IIncentiveTripSource
{
    Task<IReadOnlyList<CompletedTripFact>> ReadCompletedAsync(Guid captainId, DateTimeOffset startsAt,
        DateTimeOffset expiresAt, CancellationToken ct);
}

public interface IIncentiveSettlementRepository
{
    Task LockAsync(CancellationToken ct);
    Task<IncentiveSnapshot?> ReadAssignedAsync(Guid campaignId, Guid captainId, CancellationToken ct);
    Task<IncentiveSettlement?> FindSettlementAsync(Guid campaignId, Guid captainId, CancellationToken ct);
    Task StageSettlementAsync(IncentiveSettlement settlement, CancellationToken ct);
}

/// <summary>FIN-01 must enforce approved funding/account eligibility and stage one ledger credit
/// inside the same database transaction, keyed by (campaignId,captainId). No external payment or commit.
/// A returned ID represents a staged ledger entry, not a cash transfer.</summary>
public interface IIncentiveLedger
{
    Task<Guid> StageCreditAsync(Guid campaignId, Guid captainId, long amountMinor, string currency,
        CancellationToken ct);
}

/// <summary>Internal settlement participant. Trusted scheduler/trip/finance caller owns transaction
/// and authorization. Does not grant client access or choose funding policy.</summary>
public sealed class IncentiveSettlementParticipant(IIncentiveSettlementRepository repository,
    IIncentiveLedger ledger, TimeProvider clock)
{
    public async Task<IncentiveSettlement> SettleAsync(Guid campaignId, Guid captainId, CancellationToken ct)
    {
        if (campaignId == Guid.Empty || captainId == Guid.Empty) throw AppFault.Invalid("بيانات الحافز غير صحيحة");
        await repository.LockAsync(ct);
        var existing = await repository.FindSettlementAsync(campaignId, captainId, ct);
        if (existing is not null)
        {
            if (existing.CampaignId != campaignId || existing.CaptainId != captainId ||
                existing.LedgerEntryId == Guid.Empty || existing.AmountMinor <= 0)
                throw new AppFault(503, "storage_unavailable", "سجل تسوية الحافز غير صالح");
            return existing;
        }
        var snapshot = await repository.ReadAssignedAsync(campaignId, captainId, ct) ?? throw AppFault.Missing();
        if (snapshot.CaptainId != captainId || snapshot.Campaign.Id != campaignId) throw AppFault.Forbidden();
        var now = clock.GetUtcNow();
        var progress = snapshot.Campaign.Evaluate(captainId, snapshot.CompletedTrips, now);
        if (!progress.TargetReached || progress.EarnedRewardMinor is not long amount)
            throw new AppFault(409, "state_conflict", "لم يتحقق شرط الحافز");
        var entry = await ledger.StageCreditAsync(campaignId, captainId, amount, "YER", ct);
        if (entry == Guid.Empty)
            throw new AppFault(503, "storage_unavailable", "تعذرت تسوية الحافز");
        var settlement = new IncentiveSettlement(campaignId, captainId, entry, amount, now.ToUniversalTime());
        await repository.StageSettlementAsync(settlement, ct);
        return settlement;
    }
}
