using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Administration;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Administration;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Administration;

/// <summary>The values the deployment started with, shown until staff change them.</summary>
public sealed record ConfiguredSettings(IReadOnlyDictionary<string, string> Values);

public sealed class ServiceSettingsStore(NuqlaDbContext db) : IServiceSettings
{
    public Task<string?> ReadAsync(string key, DateTimeOffset? at, CancellationToken ct) => db.Set<SettingRevision>().AsNoTracking()
        .Where(s => s.Key == key && (at == null || s.ChangedAt <= at)).OrderByDescending(s => s.Version).Select(s => s.Value).FirstOrDefaultAsync(ct);
}

/// <summary>Settings serve every city, so only staff who work for all cities see and change them.
/// A value that moves company money waits for a second person.</summary>
public sealed class ServiceSettingsService(NuqlaDbContext db, ConfiguredSettings configured, TimeProvider clock, LiveSettings live)
{
    private const string Read = "adm-02.listSettings", Change = "adm-02.updateSetting", Kind = "setting";
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(3);

    public async Task<SettingPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        if (limit is < 1 or > 100 || cursor is not null) throw AppFault.Invalid("معاملات الصفحة غير صالحة");
        await RequireAsync(actor, Read, ct);
        var rows = new List<Setting>();
        foreach (var key in ServiceSettings.All.Where(configured.Values.ContainsKey)) rows.Add(await WireAsync(actor, key, ct));
        return new(rows);
    }

    public async Task<Setting> UpdateAsync(AuthenticatedActor actor, string key, SettingInput input, long version, CancellationToken ct)
    {
        if (!ServiceSettings.All.Contains(key, StringComparer.Ordinal) || !configured.Values.ContainsKey(key)) throw AppFault.Missing();
        var value = ServiceSettings.Normalize(key, input.Value) ?? throw AppFault.Invalid("القيمة غير صالحة أو غير مكتملة");
        await using var tx = await new EfUnitOfWork(db).BeginAsync("admin:settings", ct);
        await RequireAsync(actor, Change, ct);
        var now = clock.GetUtcNow();
        now = now.AddTicks(-(now.UtcTicks % 10)); // Stored instants have microsecond precision.
        var (current, at) = await CurrentAsync(key, ct);
        if (at != version) throw AppFault.Version();
        if (!OperatingValues.Follows(key, current, value)) throw AppFault.Invalid("لا تُحذف مدينة مستخدمة. أوقفها بدلًا من ذلك");
        var id = Id(key);
        var waiting = await db.Set<ChangeProposal>().SingleOrDefaultAsync(p => p.Kind == Kind && p.ResourceId == id, ct);
        var open = waiting is not null && waiting.CreatedAt <= now && waiting.ExpiresAt > now && waiting.ResourceVersion == at;
        if (input.Approve == true)
        {
            // The approver confirms exactly what they were shown, never a newer proposal.
            if (!open || waiting!.Digest != Digest(key, value)) throw new AppFault(409, "state_conflict", "تغيّر الاقتراح أو انتهت مدته. راجعه مرة أخرى");
            if (!waiting.ApprovableBy(actor.Id, at, Digest(key, value), now)) throw new AppFault(409, "state_conflict", "أنت من اقترح هذا التغيير. يلزم اعتماد موظف آخر");
            Apply("setting.approve");
        }
        else if (current == value)
        {
            // Entering the value in force again withdraws a waiting change.
            if (!open) throw AppFault.Invalid("لم تتغير أي قيمة");
            db.Add(new AuditEntry(actor.Id, "setting.withdraw", key, id, Text(waiting!.Payload == "-" ? "" : waiting.Payload), Text(current), now));
            db.Remove(waiting);
        }
        else if (ServiceSettings.NeedsSecondPerson(key))
        {
            if (waiting is null) db.Add(waiting = new ChangeProposal(Kind, id));
            var made = waiting.NotBefore(now);
            waiting.Propose(actor.Id, at, Digest(key, value), value.Length == 0 ? "-" : value, made, made + Lifetime);
            db.Add(new AuditEntry(actor.Id, "setting.propose", key, id, Text(current), Text(value), now));
        }
        else Apply("setting.update");
        await tx.CommitAsync(ct);
        live.Forget();
        return await WireAsync(actor, key, ct);

        string Text(string stored) => ServiceSettings.Describe(key, stored);
        void Apply(string action)
        {
            db.Add(new SettingRevision(key, at + 1, value, actor.Id, now));
            db.Add(new AuditEntry(actor.Id, action, key, id, Text(current), Text(value), now));
            if (waiting is not null) db.Remove(waiting);
        }
    }

    private async Task<(string Value, long Version)> CurrentAsync(string key, CancellationToken ct)
    {
        var row = await db.Set<SettingRevision>().AsNoTracking().Where(s => s.Key == key).OrderByDescending(s => s.Version).Select(s => new { s.Value, s.Version }).FirstOrDefaultAsync(ct);
        return row is null ? (configured.Values.GetValueOrDefault(key, ""), 1) : (row.Value, row.Version);
    }

    private async Task<Setting> WireAsync(AuthenticatedActor actor, string key, CancellationToken ct)
    {
        var (value, version) = await CurrentAsync(key, ct);
        var id = Id(key); var now = clock.GetUtcNow();
        var waiting = await db.Set<ChangeProposal>().AsNoTracking().SingleOrDefaultAsync(p => p.Kind == Kind && p.ResourceId == id && p.CreatedAt <= now && p.ExpiresAt > now && p.ResourceVersion == version, ct);
        if (waiting is null) return new(Key: key, Value: value, Version: version);
        var name = await db.Set<UserAccount>().AsNoTracking().Where(a => a.Id == waiting.RequesterId).Select(a => a.FullName).SingleOrDefaultAsync(ct);
        return new(Key: key, Value: value, Version: version, PendingValue: waiting.Payload == "-" ? "" : waiting.Payload,
            PendingByName: string.IsNullOrWhiteSpace(name) ? null : name, PendingMine: waiting.RequesterId == actor.Id, PendingExpiresAt: waiting.ExpiresAt);
    }

    private async Task RequireAsync(AuthenticatedActor actor, string permission, CancellationToken ct)
    {
        if (actor.Role != "control" || !actor.Permissions.Contains(permission, StringComparer.Ordinal)) throw AppFault.Forbidden();
        if (!await db.Set<StaffAssignment>().AsNoTracking().AnyAsync(a => a.ActorId == actor.Id && a.CityId == null, ct))
            throw new AppFault(403, "forbidden", "الإعدادات تشمل كل المدن، ويديرها من يعمل على كل المدن");
    }

    private static Guid Id(string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes("setting:" + key)).AsSpan(0, 16));
    private static string Digest(string key, string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key + "\n" + value)));
}
