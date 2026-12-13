using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Identity;

namespace Nuqla.Infrastructure.Promotions;

/// <summary>Identity adapter over the existing account entity. Newly staged rider signup is
/// visible before SaveChanges in the same scoped context. No client identity assertions.</summary>
public sealed class ReferralIdentitySource(DbContext db) : IReferralIdentitySource
{
    public async Task<ReferralRiderFacts?> ReadRiderAsync(Guid riderId, CancellationToken ct)
    {
        var tracked = db.ChangeTracker.Entries<UserAccount>()
            .SingleOrDefault(e => e.Entity.Id == riderId && e.State != EntityState.Unchanged);
        if (tracked?.State == EntityState.Deleted) return null;
        var account = tracked?.Entity ?? await db.Set<UserAccount>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == riderId, ct);
        return account is null || account.Role != "rider" ? null :
            new ReferralRiderFacts(account.Id, account.CreatedAt, account.Status == "active");
    }
}
