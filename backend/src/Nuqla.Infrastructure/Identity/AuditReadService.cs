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
    public async Task<AuditEventPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct) =>
        await ListAsync(actor, cursor, limit, new AuditFilter(null, null, null, null, null), ct);

    public async Task<AuditEventPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, AuditFilter filter, CancellationToken ct)
    {
        await RequireAsync(actor, "adm-02.listAudit", ct);
        if (limit is < 1 or > 100) throw AppFault.Invalid("حد الصفحة غير صالح");
        var rows = Filtered(db.Set<AuditEntry>().AsNoTracking(), filter);
        if (cursor is not null)
        {
            // The cursor names the last row shown; it need not match the filter any more.
            var last = Guid.TryParseExact(cursor, "N", out var id)
                ? await db.Set<AuditEntry>().AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct) : null;
            if (last is null) throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            rows = rows.Where(a => a.OccurredAt < last.OccurredAt || a.OccurredAt == last.OccurredAt && a.Id.CompareTo(last.Id) < 0);
        }
        var page = await rows.OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id).Take(limit + 1).ToListAsync(ct);
        var names = await NamesAsync(page, ct);
        return new(page.Take(limit).Select(a => Wire(a, names)).ToArray(), page.Count > limit ? page[limit - 1].Id.ToString("N", CultureInfo.InvariantCulture) : null);
    }

    private static readonly System.Text.RegularExpressions.Regex Code = new("^[a-z][a-z_]{0,39}(\\.[a-zA-Z_]{1,40})?$");

    /// <summary>The search matches the name of whoever acted, the action, what it acted on, or a reference;
    /// <see cref="AuditFilter.QueryActions"/> adds the actions whose name in the app matches it.
    /// The kinds and the period narrow everything else.</summary>
    private IQueryable<AuditEntry> Filtered(IQueryable<AuditEntry> rows, AuditFilter filter)
    {
        var kinds = Codes(filter.Kinds, "نوع العملية غير صالح");
        if (kinds.Any(k => k.Contains('.'))) throw AppFault.Invalid("نوع العملية غير صالح");
        if (kinds.Length > 0) rows = rows.Where(AnyKind(kinds));
        if (filter.From is { } from) rows = rows.Where(a => a.OccurredAt >= from);
        if (filter.To is { } to) rows = rows.Where(a => a.OccurredAt < to);
        if (filter.From is { } start && filter.To is { } end && end <= start) throw AppFault.Invalid("نهاية الفترة قبل بدايتها");
        var query = filter.Query?.Trim();
        var named = Codes(filter.QueryActions, "اسم العملية غير صالح");
        if (string.IsNullOrEmpty(query)) return named.Length == 0 ? rows : rows.Where(a => named.Contains(a.Action));
        if (query.Length > 80) throw AppFault.Invalid("نص البحث طويل");
        var pattern = "%" + query.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        var hex = query.Replace("-", "").ToLowerInvariant();
        var reference = hex.Length >= 6 && hex.All(char.IsAsciiHexDigit) ? hex : "none";
        var console = "إدارة الخادم".Contains(query, StringComparison.Ordinal);
        var actors = db.Set<UserAccount>().AsNoTracking().Where(u => EF.Functions.ILike(u.FullName, pattern, "\\")).Select(u => u.Id);
        return rows.Where(a => actors.Contains(a.ActorId) || console && a.ActorId == AuditEntry.Console ||
            EF.Functions.ILike(a.Action, pattern, "\\") || EF.Functions.ILike(a.ResourceType, pattern, "\\") || named.Contains(a.Action) ||
            a.Id.ToString().Replace("-", "").StartsWith(reference) || a.ResourceId.ToString().Replace("-", "").StartsWith(reference));
    }

    /// <summary>An action belongs to a kind when it starts with the kind and a dot.</summary>
    private static System.Linq.Expressions.Expression<Func<AuditEntry, bool>> AnyKind(string[] kinds)
    {
        var row = System.Linq.Expressions.Expression.Parameter(typeof(AuditEntry), "a");
        var action = System.Linq.Expressions.Expression.Property(row, nameof(AuditEntry.Action));
        var startsWith = typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;
        var any = kinds.Select(k => (System.Linq.Expressions.Expression)System.Linq.Expressions.Expression.Call(action, startsWith,
            System.Linq.Expressions.Expression.Constant(k + "."))).Aggregate(System.Linq.Expressions.Expression.OrElse);
        return System.Linq.Expressions.Expression.Lambda<Func<AuditEntry, bool>>(any, row);
    }

    private static string[] Codes(string? list, string invalid)
    {
        if (string.IsNullOrWhiteSpace(list)) return [];
        var codes = list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToArray();
        if (codes.Length > 60 || codes.Any(c => !Code.IsMatch(c))) throw AppFault.Invalid(invalid);
        return codes;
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

/// <summary>What the audit list is narrowed to. Every part is optional.</summary>
public sealed record AuditFilter(string? Query, string? QueryActions, string? Kinds, DateTimeOffset? From, DateTimeOffset? To);
