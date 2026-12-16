using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Identity;

public sealed record AccountActionPolicy(IReadOnlyList<string> SuspensionReasons);

/// <summary>Suspends or restores one captain. In one transaction the captain is signed
/// out everywhere, leaves duty, and the action is audited. A captain with a running
/// trip is refused, so a rider is never left with a trip nobody can finish.</summary>
public sealed class CaptainAccountService(NuqlaDbContext db, IIdempotentCommand commands, TimeProvider clock,
    CaptainDirectoryService directory, FleetDispatchService dispatch, AccountActionPolicy policy)
{
    public const string RestoreReason = "review_completed";
    private const string Permission = "id-02.changeCaptainAccount";

    public Task<Captain> ChangeAsync(AuthenticatedActor actor, Guid id, AccountAction request, long version, string key, CancellationToken ct)
    {
        if (actor.Role != "control" || !actor.Permissions.Contains(Permission, StringComparer.Ordinal)) throw AppFault.Forbidden();
        var suspend = request.Action switch { "suspend" => true, "reactivate" => false, _ => throw AppFault.Invalid("الإجراء غير معروف") };
        var notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        if (id == Guid.Empty || notes is { Length: > 1000 }) throw AppFault.Invalid("بيانات الإجراء غير صالحة");
        if (suspend ? !policy.SuspensionReasons.Contains(request.ReasonCode, StringComparer.Ordinal) : request.ReasonCode != RestoreReason)
            throw AppFault.Invalid("سبب الإجراء غير معروف");
        if (!suspend && request.Until is not null) throw AppFault.Invalid("المدة للتعليق فقط");
        return commands.ExecuteAsync(actor.Id, "changeCaptainAccount", key, new { id, version, request }, FleetTransaction.LockKey, async () =>
        {
            await new PostgresResourceAuthorization(db, clock).RequireAsync(actor, Permission, "captain", id, ct);
            var account = await db.Set<UserAccount>().SingleOrDefaultAsync(a => a.Id == id && a.Role == "captain", ct) ?? throw AppFault.Missing();
            if ((await directory.ObserveAsync(id, ct)).Version != version) throw AppFault.Version();
            var now = clock.GetUtcNow();
            if (request.Until is { } until && (until < now.AddMinutes(5) || until > now.AddYears(1))) throw AppFault.Invalid("مدة التعليق غير صالحة");
            var before = account.Status;
            if (suspend)
            {
                if (account.Status != "active") throw new AppFault(409, "state_conflict", "الحساب موقوف مسبقًا");
                if (await db.Set<TripLifecycle>().AnyAsync(t => t.CaptainId == id && (t.Status == TripLifecycleStatus.Assigned ||
                    t.Status == TripLifecycleStatus.Arriving || t.Status == TripLifecycleStatus.Arrived || t.Status == TripLifecycleStatus.InProgress), ct))
                    throw new AppFault(409, "state_conflict", "لدى الكابتن رحلة جارية. أعد إسنادها أو انتظر انتهاءها ثم علّق الحساب");
                account.Suspend();
                if (request.Until is { } end) db.Add(new AccountSuspension(id, end));
                foreach (var session in await db.Set<LoginSession>().Where(s => s.ActorId == id && s.RevokedAt == null).ToListAsync(ct)) session.Revoke(now);
            }
            else
            {
                if (account.Status != "suspended") throw new AppFault(409, "state_conflict", "الحساب غير موقوف");
                account.Reactivate();
                if (await db.Set<AccountSuspension>().SingleOrDefaultAsync(x => x.ActorId == id, ct) is { } ended) db.Remove(ended);
            }
            await db.SaveChangesAsync(ct);
            if (suspend) await dispatch.StageEligibilityRevocationAsync(id, ct);
            db.Add(new AuditEntry(actor.Id, suspend ? "captain.suspend" : "captain.reactivate", "captain", id, before,
                Describe(account.Status, request.Until) + " • " + request.ReasonCode + (notes is null ? "" : " • " + notes), now));
            await db.SaveChangesAsync(ct);
            return await directory.ObserveAsync(id, ct);
        }, ct);
    }

    private static string Describe(string status, DateTimeOffset? until) =>
        status + (until is { } end ? " حتى " + end.UtcDateTime.ToString("yyyy-MM-dd HH:mm") + " UTC" : "");
}
