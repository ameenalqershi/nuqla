using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Identity;

/// <summary>Newest-first view of the immutable audit table. Entries cover every city,
/// so only an administrator of all cities may read them.</summary>
public sealed class AuditReadService(NuqlaDbContext db, TimeProvider clock)
{
    public async Task<AuditEventPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        await RequireAsync(actor, "adm-02.listAudit", ct);
        if (limit is < 1 or > 100) throw AppFault.Invalid("حد الصفحة غير صالح");
        var rows = db.Set<AuditEntry>().AsNoTracking();
        if (cursor is not null)
        {
            var last = Guid.TryParseExact(cursor, "N", out var id) ? await rows.SingleOrDefaultAsync(a => a.Id == id, ct) : null;
            if (last is null) throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            rows = rows.Where(a => a.OccurredAt < last.OccurredAt || a.OccurredAt == last.OccurredAt && a.Id.CompareTo(last.Id) < 0);
        }
        var page = await rows.OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id).Take(limit + 1).ToListAsync(ct);
        var names = await NamesAsync(page, ct);
        return new(page.Take(limit).Select(a => Wire(a, names)).ToArray(), page.Count > limit ? page[limit - 1].Id.ToString("N", CultureInfo.InvariantCulture) : null);
    }

    public async Task<AuditDetail> GetAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        await RequireAsync(actor, "adm-02.getAuditDetail", ct);
        var row = await db.Set<AuditEntry>().AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct) ?? throw AppFault.Missing();
        var wire = Wire(row, await NamesAsync([row], ct));
        return new(wire, wire.ActorDisplayName, row.Before, row.After);
    }

    private Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<AuditEntry> rows, CancellationToken ct)
    {
        var ids = rows.Select(a => a.ActorId).Distinct().ToArray();
        return db.Set<UserAccount>().AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }
    private static AuditEvent Wire(AuditEntry a, Dictionary<Guid, string> names) => new(a.Id, a.ActorId, a.Action, a.ResourceType, a.OccurredAt,
        a.Id.ToString("N"), a.ActorId == AuditEntry.Console ? "إدارة الخادم" : names.GetValueOrDefault(a.ActorId, "حساب غير متاح"), a.ResourceId);

    private async Task RequireAsync(AuthenticatedActor actor, string permission, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (actor.Role != "control" || !await (from s in db.Set<StaffAssignment>().AsNoTracking()
            join account in db.Set<UserAccount>().AsNoTracking() on s.ActorId equals account.Id
            join session in db.Set<LoginSession>().AsNoTracking() on account.Id equals session.ActorId
            where s.ActorId == actor.Id && s.CityId == null && account.Status == "active" && account.Role == "control" &&
                account.Permissions.Contains(permission) && session.Id == actor.SessionId && session.RevokedAt == null &&
                session.UsedAt == null && session.AccessExpiresAt > now
            select s).AnyAsync(ct)) throw AppFault.Forbidden();
    }
}
