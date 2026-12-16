using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Finance;

/// <summary>Shared live identity and cursor fence for finance collection
/// reads. The caller must hold the payment and finance transaction locks.</summary>
internal static class ScopedCashFinanceRead
{
    public static Guid? Cursor(string? cursor,int limit)
    {
        if(limit is <1 or >100)throw AppFault.Invalid("حجم الصفحة غير صالح");
        if(cursor is null)return null;
        if(!Guid.TryParseExact(cursor,"N",out var id)||id==Guid.Empty)throw AppFault.Invalid("مؤشر الصفحة غير صالح");
        return id;
    }
    public static async Task<LoginSession> SessionAsync(NuqlaDbContext db,TimeProvider clock,AuthenticatedActor actor,
        string? controlPermission,CancellationToken ct)
    {
        if(actor.Id==Guid.Empty||actor.SessionId==Guid.Empty||actor.Role is not ("captain" or "control"))
            throw AppFault.Forbidden();
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var account=accounts.SingleOrDefault();var session=sessions.SingleOrDefault();
        if(account is not {Status:"active"}||account.Role!=actor.Role||session is null)
            throw InvalidSession();
        Check(clock,session);
        if(actor.Role=="control"&&(controlPermission is null||
            !account.Permissions.Contains(controlPermission,StringComparer.Ordinal)))throw AppFault.Forbidden();
        return session;
    }
    public static IQueryable<Guid> Grants(NuqlaDbContext db,AuthenticatedActor actor,string permission,string kind,
        DateTimeOffset now)=>db.Set<ResourceGrant>().AsNoTracking().Where(g=>g.ActorId==actor.Id&&
        g.Permission==permission&&g.ResourceKind==kind&&g.RevokedAt==null&&g.GrantedAt<=now).Select(g=>g.ResourceId);
    public static void Check(TimeProvider clock,LoginSession s)
    {
        var now=clock.GetUtcNow();
        if(s.CreatedAt>now||s.AccessExpiresAt<=now||s.RevokedAt is not null||s.UsedAt is not null)throw InvalidSession();
    }
    private static AppFault InvalidSession()=>new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
}
