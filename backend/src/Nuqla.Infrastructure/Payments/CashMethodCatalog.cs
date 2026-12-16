using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Payments;

/// <summary>Actual initial cash policy, not a fake payment-provider adapter.
/// No external provider or wallet checkout is advertised before selection.</summary>
public sealed class CashMethodCatalog(NuqlaDbContext db, TimeProvider clock) : ITripBookingPaymentAuthority
{
    public async Task<PaymentMethodPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,CancellationToken ct)
    {
        if(actor.Role!="rider" || actor.Id==Guid.Empty || actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(limit is <1 or >100 || cursor is not null)throw AppFault.Invalid("مؤشر الصفحة أو حجمها غير صحيح");
        if(!await IsLiveAsync(actor,ct))throw new AppFault(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
        return new([new PaymentMethod(InitialCashPolicy.MethodId,"cash","نقداً",true)]);
    }
    public async Task<bool> IsCashMethodAllowedAsync(AuthenticatedActor actor,Guid paymentMethodId,CancellationToken ct)
    {
        if(db.Database.CurrentTransaction is null)throw new InvalidOperationException("Booking owns the payment policy transaction.");
        if(actor.Role!="rider" || actor.Id==Guid.Empty || actor.SessionId==Guid.Empty ||
            paymentMethodId!=InitialCashPolicy.MethodId)return false;
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var now=clock.GetUtcNow();var session=sessions.SingleOrDefault();
        return accounts.SingleOrDefault() is {Role:"rider",Status:"active"} && session is not null &&
            session.RevokedAt is null && session.UsedAt is null && session.CreatedAt<=now && session.AccessExpiresAt>now;
    }
    private Task<bool> IsLiveAsync(AuthenticatedActor actor,CancellationToken ct)
    {
        var now=clock.GetUtcNow();
        return (from s in db.Set<LoginSession>().AsNoTracking()
                join a in db.Set<UserAccount>().AsNoTracking() on s.ActorId equals a.Id
                where s.Id==actor.SessionId && s.ActorId==actor.Id && s.RevokedAt==null && s.UsedAt==null &&
                    s.CreatedAt<=now && s.AccessExpiresAt>now && a.Role=="rider" && a.Status=="active"
                select s.Id).AnyAsync(ct);
    }
}
