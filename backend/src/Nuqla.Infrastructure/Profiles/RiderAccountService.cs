using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Application.Trips;

namespace Nuqla.Infrastructure.Profiles;

/// <summary>Suspends or restores one rider. The booking lock is held, so no booking can
/// start in between, and a rider with a running trip or request is refused.</summary>
public sealed class RiderAccountService(NuqlaDbContext db, IIdempotentCommand commands, TimeProvider clock, AccountActionPolicy policy)
{
    private const string Permission = "id-02.changeRiderAccount";

    public Task<Profile> ChangeAsync(AuthenticatedActor actor, Guid id, AccountAction request, long version, string key, CancellationToken ct)
    {
        var (suspend, notes) = policy.Check(actor, Permission, id, request);
        return commands.ExecuteAsync(actor.Id, "changeRiderAccount", key, new { id, version, request }, TripBookingTransaction.LockKey(id), async () =>
        {
            await new PostgresResourceAuthorization(db, clock).RequireAsync(actor, Permission, "rider", id, ct);
            var account = await db.Set<UserAccount>().SingleOrDefaultAsync(a => a.Id == id && a.Role == "rider", ct) ?? throw AppFault.Missing();
            if (account.Version != version) throw AppFault.Version();
            if (suspend && await db.Set<TripLifecycle>().AnyAsync(t => t.RiderId == id && (t.Status == TripLifecycleStatus.Searching ||
                t.Status == TripLifecycleStatus.Assigned || t.Status == TripLifecycleStatus.Arriving || t.Status == TripLifecycleStatus.Arrived ||
                t.Status == TripLifecycleStatus.InProgress), ct))
                throw new AppFault(409, "state_conflict", "لدى العميل رحلة أو طلب جارٍ. ألغه أو انتظر انتهاءه ثم علّق الحساب");
            db.Add(await AccountActionPolicy.ApplyAsync(db, actor, account, request, suspend, notes, clock.GetUtcNow(), ct));
            await db.SaveChangesAsync(ct);
            return new Profile(account.Id, account.FullName, account.Phone, account.Status, account.Version, account.Email);
        }, ct);
    }
}
