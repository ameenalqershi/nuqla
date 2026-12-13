using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Promotions;

namespace Nuqla.Application.Promotions;

public sealed record ReferralProfile(Guid OwnerId, string Code, string ShareUrl);

/// <summary>Returns the registered rider's existing referral profile, with an owner-configured
/// share URL. GET must not implicitly create a referral or award a reward.</summary>
public interface IReferralReader
{
    Task<ReferralProfile?> ReadAsync(Guid riderId, CancellationToken ct);
}

public sealed class ReferralReadService(IReferralReader reader)
{
    public async Task<Referral> GetAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        if (actor.Role != "rider" || actor.Id == Guid.Empty) throw AppFault.Forbidden();
        var profile = await reader.ReadAsync(actor.Id, ct) ?? throw AppFault.Missing();
        if (profile.OwnerId != actor.Id) throw AppFault.Forbidden();
        if (string.IsNullOrWhiteSpace(profile.Code) ||
            !Uri.TryCreate(profile.ShareUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) ||
            string.IsNullOrEmpty(uri.Host))
            throw new AppFault(503, "storage_unavailable", "رابط الإحالة غير متاح");
        return new Referral(profile.Code, profile.ShareUrl);
    }
}

public sealed record IncentiveSnapshot(Guid CaptainId, IncentiveCampaign Campaign,
    IReadOnlyList<CompletedTripFact> CompletedTrips, string? Tier);

/// <summary>Returns captain-scoped campaigns, ordered by campaign ID, after the optional cursor.
/// Trip facts must come from authoritative completed trips, not client assertions.</summary>
public interface IIncentiveReader
{
    Task<IReadOnlyList<IncentiveSnapshot>> ListAsync(Guid captainId, Guid? after, int take, CancellationToken ct);
}

public sealed class IncentiveReadService(IIncentiveReader reader, TimeProvider clock)
{
    public async Task<IncentivePage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        if (actor.Role != "captain" || actor.Id == Guid.Empty) throw AppFault.Forbidden();
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var parsed) || parsed == Guid.Empty)
                throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            after = parsed;
        }
        var rows = await reader.ListAsync(actor.Id, after, limit + 1, ct);
        if (rows.Any(x => x.CaptainId != actor.Id)) throw AppFault.Forbidden();
        var now = clock.GetUtcNow();
        var result = rows.Take(limit).Select(row =>
        {
            var campaign = row.Campaign;
            var progress = campaign.Evaluate(actor.Id, row.CompletedTrips, now);
            // The transport reward describes the configured campaign, not a paid amount.
            return new Incentive(campaign.Id, campaign.Title, new Money(campaign.RewardMinor, "YER"),
                progress.Progress, campaign.Target, campaign.ExpiresAt, row.Tier);
        }).ToArray();
        return new IncentivePage(result, rows.Count > limit ? result[^1].Id.ToString("N") : null);
    }
}
