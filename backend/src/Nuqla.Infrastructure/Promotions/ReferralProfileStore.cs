using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;

namespace Nuqla.Infrastructure.Promotions;

/// <summary>Independent from trip and finance providers; same scoped context as signup.
/// Serialized using the engagement lock shared by referral attribution.</summary>
public sealed class ReferralProfileStore(DbContext db) : IReferralProfileStore, IReferralReader, IReferralAttributionRepository
{
    public async Task LockAsync(CancellationToken ct)
    {
        var tx = db.Database.CurrentTransaction;
        if (tx is null || tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Referral provisioning requires caller READ COMMITTED transaction.");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({EngagementRepository.LockKey}, 0))", ct);
    }

    private ReferralProfile[] Pending() => db.ChangeTracker.Entries<ReferralProfile>()
        .Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToArray();

    public Task<ReferralProfile?> ReadAsync(Guid riderId, CancellationToken ct) =>
        db.Set<ReferralProfile>().AsNoTracking().SingleOrDefaultAsync(x => x.OwnerId == riderId, ct);

    public async Task<ReferralProfile?> FindOwnedAsync(Guid riderId, CancellationToken ct)
    {
        await LockAsync(ct);
        return Pending().SingleOrDefault(x => x.OwnerId == riderId) ?? await ReadAsync(riderId, ct);
    }

    public async Task<bool> CodeExistsAsync(string code, CancellationToken ct)
    {
        await LockAsync(ct);
        return Pending().Any(x => x.Code == code) ||
            await db.Set<ReferralProfile>().AnyAsync(x => x.Code == code, ct);
    }

    public async Task StageProfileAsync(ReferralProfile profile, CancellationToken ct)
    {
        await LockAsync(ct);
        var existing = await FindOwnedAsync(profile.OwnerId, ct);
        if (existing == profile) return;
        if (existing is not null || await CodeExistsAsync(profile.Code, ct))
            throw new AppFault(409, "state_conflict", "رمز الإحالة مسجل مسبقًا");
        db.Add(profile);
    }
    public async Task<ReferralProfile?> FindByCodeAsync(string code, CancellationToken ct)
    {
        await LockAsync(ct);
        return Pending().SingleOrDefault(x => x.Code == code) ??
            await db.Set<ReferralProfile>().AsNoTracking().SingleOrDefaultAsync(x => x.Code == code, ct);
    }

    public async Task<ReferralAttribution?> FindAttributionAsync(Guid referredId, CancellationToken ct)
    {
        await LockAsync(ct);
        return db.ChangeTracker.Entries<ReferralAttribution>().Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity).SingleOrDefault(x => x.ReferredId == referredId) ??
            await db.Set<ReferralAttribution>().AsNoTracking().SingleOrDefaultAsync(x => x.ReferredId == referredId, ct);
    }

    public async Task StageAttributionAsync(ReferralAttribution attribution, CancellationToken ct)
    {
        await LockAsync(ct);
        if (await FindAttributionAsync(attribution.ReferredId, ct) is not null)
            throw new AppFault(409, "state_conflict", "الإحالة مسجلة مسبقًا");
        db.Add(attribution);
    }
}
