using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Identity;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Dispatch;

public sealed class EfDispatchCommandSession(NuqlaDbContext db, TimeProvider clock) : IDispatchCommandSession
{
    public async Task RequireLiveAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "captain")
            throw AppFault.Forbidden();
        var now = clock.GetUtcNow();
        var live = await (from session in db.Set<LoginSession>().AsNoTracking()
            join account in db.Set<UserAccount>().AsNoTracking() on session.ActorId equals account.Id
            where session.Id == actor.SessionId && session.ActorId == actor.Id &&
                session.RevokedAt == null && session.UsedAt == null &&
                session.CreatedAt <= now && session.AccessExpiresAt > now &&
                account.Role == "captain" && account.Status == "active"
            select session.Id).AnyAsync(ct);
        if (!live)
            throw new AppFault(401, "invalid_or_expired_token", "انتهت الجلسة؛ سجّل الدخول مجددًا");
    }
}
