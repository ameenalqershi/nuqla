using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Identity;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;
namespace Nuqla.Infrastructure.Identity;

public sealed class IdentityRepository(NuqlaDbContext db) : IIdentityRepository
{
    private async Task<T?> Fresh<T>(Task<T?> query, CancellationToken ct) where T : class
    {
        var entity = await query;
        if (entity != null && db.Entry(entity).State != EntityState.Added) await db.Entry(entity).ReloadAsync(ct);
        return entity;
    }
    public Task<UserAccount?> AccountAsync(Guid id, CancellationToken ct) => Fresh(db.Set<UserAccount>().SingleOrDefaultAsync(x => x.Id == id, ct), ct);
    public Task<UserAccount?> AccountByPhoneAsync(string phone, string role, CancellationToken ct) => Fresh(db.Set<UserAccount>().SingleOrDefaultAsync(x => x.Phone == phone && x.Role == role, ct), ct);
    public Task<LoginChallenge?> ChallengeAsync(Guid id, CancellationToken ct) => Fresh(db.Set<LoginChallenge>().SingleOrDefaultAsync(x => x.Id == id, ct), ct);
    public async Task<IReadOnlyList<LoginChallenge>> RecentChallengesAsync(string phone, DateTimeOffset since, CancellationToken ct)
        => await db.Set<LoginChallenge>().Where(x => x.Phone == phone && x.CreatedAt >= since).ToListAsync(ct);
    public Task<LoginSession?> SessionByAccessAsync(string hash, CancellationToken ct) => Fresh(db.Set<LoginSession>().SingleOrDefaultAsync(x => x.AccessHash == hash, ct), ct);
    public Task<LoginSession?> SessionByRefreshAsync(string hash, CancellationToken ct) => Fresh(db.Set<LoginSession>().SingleOrDefaultAsync(x => x.RefreshHash == hash, ct), ct);
    public async Task<IReadOnlyList<LoginSession>> FamilyAsync(Guid familyId, CancellationToken ct) => await db.Set<LoginSession>().Where(x => x.FamilyId == familyId).ToListAsync(ct);
    public Task<AdminCredential?> AdminAsync(string email, CancellationToken ct) => Fresh(db.Set<AdminCredential>().SingleOrDefaultAsync(x => x.Email == email, ct), ct);
    public async Task EndDueSuspensionAsync(UserAccount account, DateTimeOffset now, CancellationToken ct)
    {
        if (account.Status == "pendingDeletion")
        {
            // Signing in again withdraws a deletion request that is not due yet.
            var deletion = await db.Set<AccountDeletion>().SingleOrDefaultAsync(x => x.ActorId == account.Id, ct);
            if (deletion is null || deletion.ErasedAt is not null) return;
            db.Remove(deletion);
            account.Reactivate();
            return;
        }
        if (account.Status != "suspended") return;
        var suspension = await db.Set<AccountSuspension>().SingleOrDefaultAsync(x => x.ActorId == account.Id, ct);
        if (suspension is null || suspension.Until > now) return;
        db.Remove(suspension);
        account.Reactivate();
    }
    public async Task<StaffSecurity> StaffSecurityAsync(CancellationToken ct) =>
        (await db.Set<StaffSecurityPolicy>().AsNoTracking().SingleOrDefaultAsync(ct))?.Values ?? StaffSecurity.Initial;
    public void Add(UserAccount account) => db.Add(account);
    public void Add(LoginChallenge challenge) => db.Add(challenge);
    public void Add(LoginSession session) => db.Add(session);
    public void Add(AdminCredential credential) => db.Add(credential);
}
