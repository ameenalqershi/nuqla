using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Fleet;

/// <summary>Internal exact observed online/busy duration, bounded by a caller's
/// explicitly approved presence interval. Break and offline do not count.
/// Unknown pre-observation history is not converted into zero hours.
/// No public endpoint or commercial earnings policy is implied.</summary>
public sealed class DutyHistoryReader(NuqlaDbContext db,TimeProvider clock)
{
    public sealed record Result(DateTimeOffset From,DateTimeOffset To,DateTimeOffset? KnownFrom,decimal ObservedOnlineSeconds)
    {
        public bool FullWindowKnown=>KnownFrom==From;
    }

    public async Task<Result> ReadAsync(Guid captain,DateTimeOffset from,DateTimeOffset to,
        TimeSpan presenceLimit,CancellationToken ct)
    {
        if(captain==Guid.Empty || from>=to || to>clock.GetUtcNow() || to-from>TimeSpan.FromDays(31) ||
            presenceLimit<=TimeSpan.Zero || presenceLimit>TimeSpan.FromHours(1))
            throw new ArgumentException("Bounded historical interval and explicit presence policy required.");
        if(db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Duty history read owns a clean transaction.");
        // PostgreSQL stores timestamps to microseconds. Normalize the query
        // window to that precision and compare duration using exact ticks.
        from=Persisted(from);to=Persisted(to);
        if(from>=to)throw new ArgumentException("Historical interval below storage precision.");
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        return await ReadUnderFleetLockAsync(captain,from,to,presenceLimit,ct);
    }

    internal async Task<Result> ReadUnderFleetLockAsync(Guid captain,DateTimeOffset from,DateTimeOffset to,
        TimeSpan presenceLimit,CancellationToken ct)
    {
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        if(captain==Guid.Empty||from>=to||to>clock.GetUtcNow()||to-from>TimeSpan.FromDays(31)||
            presenceLimit<=TimeSpan.Zero||presenceLimit>TimeSpan.FromHours(1))
            throw new ArgumentException("Bounded historical interval and explicit presence policy required.");
        from=Persisted(from);to=Persisted(to);
        if(from>=to)throw new ArgumentException("Historical interval below storage precision.");
        var first=await db.Set<DutyObservation>().Where(e=>e.CaptainId==captain && e.ObservedAt<=to)
            .MinAsync(e=>(DateTimeOffset?)e.ObservedAt,ct);
        if(first is null)return new(from,to,null,0);
        var known=first.Value>from?first.Value:from;
        // Predecessor at the start boundary + all later observations. Heartbeat
        // freshness is bounded independently of the next state change, so a
        // disconnected online captain cannot accrue unlimited hours.
        var seconds=await db.Database.SqlQuery<decimal>($"""
            WITH previous AS (
                SELECT * FROM fleet.duty_observations
                WHERE "CaptainId"={captain} AND "ObservedAt"<={from}
                ORDER BY "ObservedAt" DESC,"Version" DESC LIMIT 1
            ), events AS (
                SELECT * FROM previous
                UNION ALL
                SELECT * FROM fleet.duty_observations
                WHERE "CaptainId"={captain} AND "ObservedAt">{from} AND "ObservedAt"<={to}
            ), intervals AS (
                SELECT *,LEAD("ObservedAt",1,{to}) OVER (ORDER BY "ObservedAt","Version") AS next_at
                FROM events
            )
            SELECT COALESCE(SUM(GREATEST(0,EXTRACT(EPOCH FROM (
                LEAST(next_at,{to},"LastHeartbeat"+{presenceLimit}) -
                GREATEST("ObservedAt",{from},"LastHeartbeat"))))),0)::numeric AS "Value"
            FROM intervals WHERE "State" IN ('Online','Busy') AND "LastHeartbeat" IS NOT NULL
            """).SingleAsync(ct);
        if(seconds<0 || seconds>(to-known).Ticks/(decimal)TimeSpan.TicksPerSecond)
            throw new InvalidOperationException("Invalid observed duty duration.");
        return new(from,to,known,seconds);
    }

    private static DateTimeOffset Persisted(DateTimeOffset at)=>
        new(at.UtcTicks-at.UtcTicks%10,TimeSpan.Zero);
}
