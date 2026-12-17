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
public sealed class CashMethodCatalog(NuqlaDbContext db, TimeProvider clock, Nuqla.Application.Payments.IPaymentGateway? gateway = null) : ITripBookingPaymentAuthority
{
    public async Task<PaymentMethodPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,CancellationToken ct)
    {
        if(actor.Role!="rider" || actor.Id==Guid.Empty || actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(limit is <1 or >100 || cursor is not null)throw AppFault.Invalid("مؤشر الصفحة أو حجمها غير صحيح");
        if(!await IsLiveAsync(actor,ct))throw new AppFault(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
        var cash=new PaymentMethod(InitialCashPolicy.MethodId,"cash","نقداً",true);
        if(gateway is null)return new([cash]);
        var off=await db.Set<ProviderSwitch>().Where(s=>!s.Enabled).Select(s=>s.ProviderId).ToListAsync(ct);
        // A trip is booked with cash; these can pay it once it has finished.
        return new([cash,new PaymentMethod(PaymentSettlement.WalletProvider,"wallet",gateway.Mode=="sandbox"?"محفظة نقلة (تجريبية)":"محفظة نقلة",true),
            ..gateway.Providers.Select(p=>new PaymentMethod(p.Id,"provider",p.Name,!off.Contains(p.Id),p.Id,p.Name))]);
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
