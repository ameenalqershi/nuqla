using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Identity;

namespace Nuqla.Infrastructure.Safety;

internal static class SafetyActor
{
    /// <summary>The account and session are still valid now, whatever the token says.</summary>
    public static async Task RequireAsync(DbContext db, TimeProvider clock, AuthenticatedActor actor, CancellationToken ct, string? permission = null)
    {
        var now = clock.GetUtcNow();
        var live = await (from account in db.Set<UserAccount>().AsNoTracking()
            join session in db.Set<LoginSession>().AsNoTracking() on account.Id equals session.ActorId
            where account.Id == actor.Id && account.Role == actor.Role && account.Status == "active" && session.Id == actor.SessionId &&
                session.RevokedAt == null && session.UsedAt == null && session.CreatedAt <= now && session.AccessExpiresAt > now &&
                (permission == null || account.Permissions.Contains(permission))
            select account.Id).AnyAsync(ct);
        if (!live) throw permission is null ? new AppFault(401, "invalid_or_expired_token", "انتهت الجلسة؛ سجّل الدخول مجددًا") : AppFault.Forbidden();
    }
}
