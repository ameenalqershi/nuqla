using System.Data;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Geography;

public sealed record FleetPresence(TimeSpan Maximum);

/// <summary>The fleet of the staff member's city, or of the captain's own city, counted in one
/// repeatable-read snapshot. An available captain is online, recently heard from, and located
/// inside an enabled zone. Everyone else who is approved and not on a trip counts as offline.</summary>
public sealed class LiveFleetDemand(NuqlaDbContext db, TimeProvider clock, FleetPresence presence, DocumentRequirements documents) : IFleetDemandAuthority
{
    private long snapshot;

    public async Task<FleetDemandFacts?> ReadAsync(AuthenticatedActor actor, string operation, Guid? cityId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        snapshot = await db.Database.SqlQuery<long>($"""SELECT pg_snapshot_xmax(pg_current_snapshot())::text::bigint AS "Value" """).SingleAsync(ct);
        var (allowed, city) = await ScopeAsync(actor, operation, ct);
        if (!allowed) return null;
        if (cityId is { } asked && city is { } own && asked != own) throw AppFault.Forbidden();
        city ??= cityId;
        var now = clock.GetUtcNow();
        var fresh = now - presence.Maximum;
        var zones = (await db.Set<ServiceZoneRow>().AsNoTracking().Where(z => z.Enabled && (city == null || z.CityId == city)).OrderBy(z => z.Id).ToListAsync(ct))
            .Select(z => z.ToDomain()).ToArray();
        var captains = db.Set<UserAccount>().AsNoTracking().Where(a => a.Role == "captain" && a.Status == "active" &&
            (city == null || db.Set<CaptainRegistrationRecord>().Any(r => r.CaptainId == a.Id && r.CityId == city))).Select(a => a.Id);
        var duty = db.Set<FleetDutyRecord>().AsNoTracking().Where(d => d.LastHeartbeat > fresh && d.LastHeartbeat <= now && captains.Contains(d.CaptainId));
        var busy = await duty.Where(d => d.State == DutyState.Busy).Select(d => d.CaptainId).ToListAsync(ct);
        var inside = await AvailableAsync(db, zones, captains, fresh, now, ct);
        var policy = documents.Id; var revision = documents.Version;
        var approved = await db.Set<CaptainReviewRevision>().AsNoTracking().Where(r => r.ApprovedPolicyId == policy && r.ApprovedPolicyVersion == revision &&
            captains.Contains(r.CaptainId)).Select(r => r.CaptainId).ToListAsync(ct);
        var offline = approved.Except(busy).Except(inside.Select(x => x.CaptainId)).Count();
        var pending = (await db.Set<TripLifecycle>().AsNoTracking().Where(t => t.Status == TripLifecycleStatus.Searching).GroupBy(t => t.ZoneId)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct)).ToDictionary(x => x.Key, x => x.Count);
        var available = inside.CountBy(x => x.ZoneId).ToDictionary();
        return new(snapshot, now, true, inside.Length, busy.Count, offline, zones.Select(z => new ZoneDemandFacts(z.Id, z.CityId, z.Name, z.Version,
            available.GetValueOrDefault(z.Id), pending.GetValueOrDefault(z.Id), z.Center)).ToArray());
    }

    /// <summary>Online captains, recently heard from, each with the enabled zone they stand in.</summary>
    internal static async Task<(Guid CaptainId, Guid ZoneId)[]> AvailableAsync(NuqlaDbContext db, ServiceZone[] zones, IQueryable<Guid> captains,
        DateTimeOffset fresh, DateTimeOffset now, CancellationToken ct)
    {
        var located = await (from d in db.Set<FleetDutyRecord>().AsNoTracking()
            join l in db.Set<CaptainLocationRow>().AsNoTracking() on d.CaptainId equals l.CaptainId
            where d.State == DutyState.Online && d.LastHeartbeat > fresh && d.LastHeartbeat <= now && l.RecordedAt > fresh && l.RecordedAt <= now &&
                captains.Contains(d.CaptainId)
            select new { d.CaptainId, l.Latitude, l.Longitude }).ToListAsync(ct);
        return located.Select(l => (l.CaptainId, Zone: zones.FirstOrDefault(z => z.Contains(new(l.Latitude, l.Longitude)))))
            .Where(x => x.Zone is not null).Select(x => (x.CaptainId, x.Zone!.Id)).ToArray();
    }

    public async Task<bool> IsCurrentAsync(AuthenticatedActor actor, string operation, Guid? cityId, long revision, CancellationToken ct)
    {
        var (allowed, city) = await ScopeAsync(actor, operation, ct);
        return allowed && revision == snapshot && (cityId is null || city is null || city == cityId);
    }

    // Staff without a city see every city. A captain without a registered city sees nothing.
    private async Task<(bool Allowed, Guid? City)> ScopeAsync(AuthenticatedActor actor, string operation, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var account = await (from a in db.Set<UserAccount>().AsNoTracking()
            join s in db.Set<LoginSession>().AsNoTracking() on a.Id equals s.ActorId
            where a.Id == actor.Id && a.Role == actor.Role && a.Status == "active" && s.Id == actor.SessionId && s.RevokedAt == null && s.UsedAt == null &&
                s.CreatedAt <= now && s.AccessExpiresAt > now
            select a).SingleOrDefaultAsync(ct);
        if (account is null) return default;
        if (account.Role == "captain")
        {
            var home = await db.Set<CaptainRegistrationRecord>().AsNoTracking().Where(r => r.CaptainId == account.Id).Select(r => (Guid?)r.CityId).SingleOrDefaultAsync(ct);
            return (home is not null, home);
        }
        if (account.Role != "control" || !account.Permissions.Contains("map-01." + operation, StringComparer.Ordinal)) return default;
        var staff = await db.Set<StaffAssignment>().AsNoTracking().Where(a => a.ActorId == account.Id).Select(a => new { a.CityId }).SingleOrDefaultAsync(ct);
        return (staff is not null, staff?.CityId);
    }
}
