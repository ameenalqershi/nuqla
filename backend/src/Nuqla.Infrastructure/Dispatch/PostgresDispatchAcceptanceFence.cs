using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Dispatch;

/// <summary>Opt-in transaction participant. Trip -> sorted offers -> fleet ->
/// geography -> captain. Account/session row SHARE fences are acquired under
/// fleet, before location, and retained until the caller commits. Identity
/// writers that also reconcile duty must acquire fleet before account updates.</summary>
public sealed class PostgresDispatchAcceptanceFence(NuqlaDbContext db, TimeProvider clock)
    : IDispatchAcceptanceFence
{
    public async Task AcquireOffersAsync(Guid tripId, IReadOnlyList<Guid> offerIds, CancellationToken ct)
    {
        await RequireLockAsync(TripTransaction.LockKey(tripId), ct);
        if (offerIds.Count == 0 || offerIds.Any(x => x == Guid.Empty) ||
            !offerIds.SequenceEqual(offerIds.Distinct().Order()))
            throw new ArgumentException("Offer locks must be distinct and sorted.");
        foreach (var id in offerIds)
            await AcquireAsync("dispatch:offer:" + id, ct);
    }

    public Task AcquireFleetAsync(CancellationToken ct) => AcquireAsync(FleetTransaction.LockKey, ct);

    public async Task<DateTimeOffset> LockLiveCaptainAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "captain")
            throw AppFault.Forbidden();
        var accounts = await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id" = {actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions = await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id" = {actor.SessionId} AND "ActorId" = {actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var account = accounts.SingleOrDefault();
        var session = sessions.SingleOrDefault();
        var now = clock.GetUtcNow();
        if (account is not { Status: "active", Role: "captain" } ||
            session is null || session.RevokedAt is not null || session.UsedAt is not null ||
            session.CreatedAt > now || session.AccessExpiresAt <= now)
            throw new AppFault(401, "invalid_or_expired_token", "انتهت الجلسة؛ سجّل الدخول مجددًا");
        return session.AccessExpiresAt;
    }

    public async Task AcquireLocationAsync(Guid captainId, CancellationToken ct)
    {
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        await AcquireAsync(ZoneCatalogTransaction.LockKey, ct);
        await new PostgresFleetLocationTransaction(db).AcquireCaptainAsync(captainId, ct);
    }

    private async Task AcquireAsync(string key, CancellationToken ct)
    {
        RequireTransaction();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is not { } tx ||
            tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Dispatch requires caller-owned READ COMMITTED.");
    }

    private async Task RequireLockAsync(string key, CancellationToken ct)
    {
        RequireTransaction();
        var held = await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM pg_locks WHERE locktype = 'advisory' AND pid = pg_backend_pid()
                AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                AND granted AND mode = 'ExclusiveLock' AND objsubid = 1
                AND classid::bigint = ((hashtextextended({key},0) >> 32) & 4294967295)
                AND objid::bigint = (hashtextextended({key},0) & 4294967295)
            ) AS "Value"
            """).SingleAsync(ct);
        if (!held) throw new InvalidOperationException("Trip lock must be held before offer locks.");
    }
}
