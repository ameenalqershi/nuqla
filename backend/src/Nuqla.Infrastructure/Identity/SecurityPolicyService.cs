using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Identity;

/// <summary>Staff sign-in rules of the original control screen 66. They serve every
/// city, so only staff who work for all cities may change them.</summary>
public sealed class SecurityPolicyService(NuqlaDbContext db, IIdempotentCommand commands, TimeProvider clock)
{
    private const string Read = "id-02.getSecurityPolicy", Change = "id-02.updateSecurityPolicy";

    public async Task<SecurityPolicy> GetAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        if (!May(actor, Read) || !await Staff(actor).AnyAsync(ct)) throw AppFault.Forbidden();
        var row = await db.Set<StaffSecurityPolicy>().AsNoTracking().SingleOrDefaultAsync(ct);
        return Wire(row?.Values ?? StaffSecurity.Initial, row?.Version ?? 1);
    }

    public Task<SecurityPolicy> UpdateAsync(AuthenticatedActor actor, SecurityPolicyInput input, long version, string key, CancellationToken ct)
    {
        if (!May(actor, Change)) throw AppFault.Forbidden();
        if (!input.StaffMfaRequired) throw AppFault.Invalid("المصادقة الثنائية إلزامية لكل الموظفين ولا يمكن إيقافها");
        if (!input.FinancialApprovalRequired) throw AppFault.Invalid("اعتماد العمليات المالية من شخص ثانٍ إلزامي ولا يمكن إيقافه");
        var next = new StaffSecurity(input.SessionMinutes, input.MaxLoginAttempts);
        if (!next.IsValid) throw AppFault.Invalid("مدة الجلسة من 10 إلى 1440 دقيقة، ومحاولات الدخول من 3 إلى 10");
        return commands.ExecuteAsync(actor.Id, "updateSecurityPolicy", key, new { version, input }, "identity:staff-security", async () =>
        {
            if (!await Staff(actor).AnyAsync(a => a.CityId == null, ct))
                throw new AppFault(403, "forbidden", "سياسة الأمان تشمل كل المدن، ويعدلها من يعمل على كل المدن");
            var row = await db.Set<StaffSecurityPolicy>().SingleOrDefaultAsync(ct);
            if ((row?.Version ?? 1) != version) throw AppFault.Version();
            var before = row?.Values ?? StaffSecurity.Initial;
            if (before == next) throw AppFault.Invalid("لم تتغير أي قيمة");
            var now = clock.GetUtcNow();
            now = now.AddTicks(-(now.UtcTicks % 10)); // Stored instants have microsecond precision.
            if (row is null) db.Add(row = new StaffSecurityPolicy(next, now, version + 1));
            else row.Change(next, now);
            db.Add(new AuditEntry(actor.Id, "security.update", "security", row.Id, Describe(before), Describe(next), now));
            await db.SaveChangesAsync(ct);
            return Wire(row.Values, row.Version);
        }, ct);
    }

    private static bool May(AuthenticatedActor actor, string permission) =>
        actor.Role == "control" && actor.Permissions.Contains(permission, StringComparer.Ordinal);
    private IQueryable<StaffAssignment> Staff(AuthenticatedActor actor) => db.Set<StaffAssignment>().AsNoTracking().Where(a => a.ActorId == actor.Id);
    private static SecurityPolicy Wire(StaffSecurity v, long version) => new(StaffMfaRequired: true, SessionMinutes: v.SessionMinutes,
        MaxLoginAttempts: v.MaxLoginAttempts, FinancialApprovalRequired: true, Version: version);
    private static string Describe(StaffSecurity v) => $"انتهاء الجلسة {v.SessionMinutes} دقيقة • محاولات الدخول {v.MaxLoginAttempts}";
}
