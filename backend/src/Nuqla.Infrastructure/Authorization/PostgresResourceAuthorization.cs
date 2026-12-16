using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Authorization;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;

namespace Nuqla.Infrastructure.Authorization;

/// <summary>Live persisted identity and exact grant, fenced against concurrent revocation
/// until the caller commits. Call after business locks, before protected mutation.
/// Never trust permission claims alone or acquire business locks after this fence.</summary>
public sealed class PostgresResourceAuthorization(DbContext db, TimeProvider clock) : IResourceAuthorization
{
    public async Task<long> RequireAsync(AuthenticatedActor actor, string permission, string resourceKind,
        Guid resourceId, CancellationToken ct)
    {
        if (actor.Role != "control" || actor.Id == Guid.Empty || actor.SessionId == Guid.Empty ||
            resourceId == Guid.Empty || !ResourceGrant.ValidKey(permission) || !ResourceGrant.ValidKey(resourceKind))
            throw AppFault.Forbidden();
        if (db.Database.CurrentTransaction is not { } transaction ||
            transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Resource authorization requires caller-owned READ COMMITTED.");
        // Never authorize using persisted state while a conflicting change is staged locally.
        if (db.ChangeTracker.Entries<UserAccount>().Any(e => e.Entity.Id == actor.Id &&
                e.State is EntityState.Modified or EntityState.Deleted or EntityState.Added) ||
            db.ChangeTracker.Entries<LoginSession>().Any(e => e.Entity.Id == actor.SessionId &&
                e.State is EntityState.Modified or EntityState.Deleted or EntityState.Added) ||
            db.ChangeTracker.Entries<ResourceGrant>().Any(e => e.Entity.ActorId == actor.Id &&
                e.State is EntityState.Modified or EntityState.Deleted or EntityState.Added))
            throw AppFault.Forbidden();
        // Lock the persisted account, then session, then scoped grant. Parameterized values only.
        if ((await db.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM identity.accounts WHERE "Id" = {actor.Id} FOR SHARE
            """).ToListAsync(ct)).Count != 1) throw AppFault.Forbidden();
        if ((await db.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM identity.sessions WHERE "Id" = {actor.SessionId} AND "ActorId" = {actor.Id} FOR SHARE
            """).ToListAsync(ct)).Count != 1) throw AppFault.Forbidden();
        var exact = await db.Database.SqlQuery<long>($"""
            SELECT "Version" AS "Value" FROM "authorization".resource_grants
            WHERE "ActorId" = {actor.Id} AND "Permission" = {permission}
              AND "ResourceKind" = {resourceKind} AND "ResourceId" = {resourceId} FOR SHARE
            """).ToListAsync(ct);
        // Without an exact grant, the staff member's own city may cover the resource.
        var assigned = exact.Count != 0 || db.Model.FindEntityType(typeof(StaffAssignment)) is null ? [] :
            await db.Database.SqlQuery<long>($"""
                SELECT "Version" AS "Value" FROM "authorization".staff_assignments WHERE "ActorId" = {actor.Id} FOR SHARE
                """).ToListAsync(ct);
        if (exact.Count + assigned.Count != 1) throw AppFault.Forbidden();
        // Avoid returning tracked stale values from the caller's DbContext.
        var account = await db.Set<UserAccount>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == actor.Id, ct);
        var session = await db.Set<LoginSession>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == actor.SessionId &&
            x.ActorId == actor.Id, ct);
        var grant = await db.Set<ResourceGrant>().AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id &&
            x.Permission == permission && x.ResourceKind == resourceKind && x.ResourceId == resourceId, ct);
        var now = clock.GetUtcNow();
        if (account is not { Role: "control", Status: "active" } ||
            !account.Permissions.Contains(permission, StringComparer.Ordinal) ||
            session is null || session.RevokedAt is not null || session.UsedAt is not null || session.CreatedAt > now || session.AccessExpiresAt <= now ||
            (grant is not null && !grant.Allows(actor.Id, permission, resourceKind, resourceId, now)) ||
            (grant is null && !await StaffScope.Resources(db, actor.Id, permission, resourceKind, now).AnyAsync(id => id == resourceId, ct)))
            throw AppFault.Forbidden();
        return grant?.Version ?? assigned[0];
    }
}
