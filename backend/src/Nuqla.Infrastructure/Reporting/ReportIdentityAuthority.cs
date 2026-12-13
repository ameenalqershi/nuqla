using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Domain.Identity;

namespace Nuqla.Infrastructure.Reporting;

/// <summary>Fresh read-only identity projection, never exposes token hashes.
/// Separate data scope must authorize resources. Background jobs require an
/// existing active access session; this policy requires owner approval.</summary>
public sealed class ReportIdentityAuthority(DbContext db, TimeProvider clock)
    : IReportSessionAuthority, IReportExportAuthority
{
    private IQueryable<LoginSession> ActiveSessions(Guid actorId, DateTimeOffset now) =>
        db.Set<LoginSession>().AsNoTracking().Where(session =>
            session.ActorId == actorId && session.RevokedAt == null && session.UsedAt == null &&
            session.CreatedAt <= now && session.AccessExpiresAt > now);

    private IQueryable<AuthenticatedActor> Project(IQueryable<LoginSession> sessions) =>
        from session in sessions
        join account in db.Set<UserAccount>().AsNoTracking() on session.ActorId equals account.Id
        where account.Role == "control" && account.Status == "active"
        select new AuthenticatedActor(account.Id, session.Id, account.Role, account.Permissions);

    public Task<AuthenticatedActor?> ReadCurrentAsync(Guid actorId, Guid sessionId, CancellationToken ct)
    {
        if (actorId == Guid.Empty || sessionId == Guid.Empty) return Task.FromResult<AuthenticatedActor?>(null);
        return Project(ActiveSessions(actorId, clock.GetUtcNow()).Where(x => x.Id == sessionId)).SingleOrDefaultAsync(ct);
    }

    public Task<AuthenticatedActor?> ResolveAsync(Guid ownerId, CancellationToken ct)
    {
        if (ownerId == Guid.Empty) return Task.FromResult<AuthenticatedActor?>(null);
        // An account has the same current permissions across active sessions.
        return Project(ActiveSessions(ownerId, clock.GetUtcNow()).OrderBy(x => x.Id).Take(1)).SingleOrDefaultAsync(ct);
    }
}
