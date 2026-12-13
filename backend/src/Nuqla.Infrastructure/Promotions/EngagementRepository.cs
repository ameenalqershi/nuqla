using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;

namespace Nuqla.Infrastructure.Promotions;

/// <summary>Explicitly registered only after serial shared integration. Use the same scoped
/// NuqlaDbContext as signup, trip facts and finance. No independent commit or payment.</summary>
public sealed class EngagementRepository(DbContext db, IIncentiveTripSource trips) :
    IIncentiveReader, IIncentiveSettlementRepository, IReferralReader, IReferralAttributionRepository
{
    public const string LockKey = "promotions:engagement";

    public async Task LockAsync(CancellationToken ct)
    {
        var tx = db.Database.CurrentTransaction;
        if (tx is null || tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Engagement mutation requires caller READ COMMITTED transaction.");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({LockKey}, 0))", ct);
    }

    private ReferralProfileStore Referrals => new(db);
    public Task<ReferralProfile?> ReadAsync(Guid riderId, CancellationToken ct) => Referrals.ReadAsync(riderId, ct);
    public Task<ReferralProfile?> FindByCodeAsync(string code, CancellationToken ct) => Referrals.FindByCodeAsync(code, ct);
    public Task<ReferralAttribution?> FindAttributionAsync(Guid referredId, CancellationToken ct) =>
        Referrals.FindAttributionAsync(referredId, ct);
    public Task StageAttributionAsync(ReferralAttribution attribution, CancellationToken ct) =>
        Referrals.StageAttributionAsync(attribution, ct);

    public async Task<IReadOnlyList<IncentiveSnapshot>> ListAsync(Guid captainId, Guid? after,
        int take, CancellationToken ct)
    {
        var rows = await (from a in db.Set<IncentiveAssignment>().AsNoTracking()
                          join c in db.Set<IncentiveCampaign>().AsNoTracking() on a.CampaignId equals c.Id
                          where a.CaptainId == captainId && (after == null || c.Id.CompareTo(after.Value) > 0)
                          orderby c.Id
                          select new { Assignment = a, Campaign = c }).Take(take).ToListAsync(ct);
        var result = new List<IncentiveSnapshot>(rows.Count);
        foreach (var row in rows)
            result.Add(await Snapshot(row.Assignment, row.Campaign, ct));
        return result;
    }

    public async Task<IncentiveSnapshot?> ReadAssignedAsync(Guid campaignId, Guid captainId, CancellationToken ct)
    {
        var row = await (from a in db.Set<IncentiveAssignment>().AsNoTracking()
                         join c in db.Set<IncentiveCampaign>().AsNoTracking() on a.CampaignId equals c.Id
                         where a.CampaignId == campaignId && a.CaptainId == captainId
                         select new { Assignment = a, Campaign = c }).SingleOrDefaultAsync(ct);
        return row is null ? null : await Snapshot(row.Assignment, row.Campaign, ct);
    }

    private async Task<IncentiveSnapshot> Snapshot(IncentiveAssignment assignment, IncentiveCampaign campaign,
        CancellationToken ct) => new(assignment.CaptainId, campaign,
        await trips.ReadCompletedAsync(assignment.CaptainId, campaign.StartsAt, campaign.ExpiresAt, ct), assignment.Tier);

    public async Task<IncentiveSettlement?> FindSettlementAsync(Guid campaignId, Guid captainId, CancellationToken ct) =>
        db.ChangeTracker.Entries<IncentiveSettlement>().Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity).SingleOrDefault(x => x.CampaignId == campaignId && x.CaptainId == captainId) ??
        await db.Set<IncentiveSettlement>().AsNoTracking().SingleOrDefaultAsync(
            x => x.CampaignId == campaignId && x.CaptainId == captainId, ct);

    public async Task StageSettlementAsync(IncentiveSettlement settlement, CancellationToken ct)
    {
        await LockAsync(ct);
        if (await FindSettlementAsync(settlement.CampaignId, settlement.CaptainId, ct) is not null)
            throw new AppFault(409, "state_conflict", "الحافز مسوّى مسبقًا");
        db.Add(settlement);
    }
}
