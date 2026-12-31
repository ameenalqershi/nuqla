using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Direct cash attestation by the assigned captain after completion.
/// Does not move wallet funds or certify bank settlement. Durable replay
/// identity lives on the trip and is reauthorized even for retries.</summary>
public sealed class CashConfirmationService(NuqlaDbContext db,TimeProvider clock)
{
    public async Task<TripCashConfirmation> ConfirmAsync(AuthenticatedActor actor,Guid tripId,long version,string key,CancellationToken ct)
    {
        if(actor.Role!="captain" || actor.Id==Guid.Empty || actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(tripId==Guid.Empty || version<1 || !Regex.IsMatch(key,@"\A[!-~]{16,128}\z"))throw AppFault.Invalid("بيانات تأكيد النقد غير صحيحة");
        if(db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())throw new InvalidOperationException("Cash confirmation owns a clean transaction.");
        db.ChangeTracker.Clear();
        var hash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        await using var tx=await new EfUnitOfWork(db).BeginAsync("cash-confirmation:"+actor.Id+":"+hash,ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({TripTransaction.LockKey(tripId)}, 0))",ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({PaymentService.LockKey}, 0))",ct);
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var session=sessions.SingleOrDefault();
        if(accounts.SingleOrDefault() is not {Role:"captain",Status:"active"} || session is null)throw InvalidSession();
        CheckSession(session);
        var trip=await db.Set<TripLifecycle>().SingleOrDefaultAsync(t=>t.Id==tripId && t.CaptainId==actor.Id,ct)??throw AppFault.Missing();
        var previous=await db.Set<TripLifecycle>().AsNoTracking().SingleOrDefaultAsync(t=>
            t.CaptainId==actor.Id && t.CashConfirmationKeyHash==hash,ct);
        if(previous is not null)
        {
            if(previous.Id!=tripId || previous.CashConfirmationRequestVersion!=version)
                throw new AppFault(409,"idempotency_conflict","استُخدم مفتاح الطلب لبيانات مختلفة");
            CheckSession(session);
            return Receipt(previous);
        }
        if(trip.Version!=version)throw AppFault.Version();
        // The rider asked a provider to pay: cash taken now could be a second payment.
        if(await db.Set<PaymentOperation>().AnyAsync(p=>p.TripId==tripId && p.Kind==PaymentKind.Fare && p.Status==PaymentStatus.Pending,ct))
            throw new AppFault(409,"payment_pending","الراكب يدفع إلكترونيًا الآن. لا تستلم منه نقدًا حتى تظهر نتيجة الدفع");
        if(trip.Status!=TripLifecycleStatus.Completed || trip.PaymentMethodId!=InitialCashPolicy.MethodId ||
            trip.CashConfirmedAt is not null || trip.FinalFareMinor is null ||
            await db.Set<PaymentOperation>().AnyAsync(p=>p.TripId==tripId && p.Kind==PaymentKind.Fare && p.Status!=PaymentStatus.Failed,ct))
            throw new AppFault(409,"state_conflict","الرحلة غير مؤهلة لتأكيد النقد");
        CheckSession(session);
        try{trip.ConfirmCash(version,actor.Id,hash,clock.GetUtcNow());}
        catch(InvalidOperationException){throw new AppFault(409,"state_conflict","تعذر تأكيد النقد");}
        // A settled period is closed. Only a server whose clock is behind can stamp a trip into it, and no
        // settlement would ever collect that trip. Preparing a settlement takes the same payment lock, so
        // the captain's settlements cannot change before this commits.
        var at=trip.CashConfirmedAt!.Value;
        if(await db.Set<CashSettlementDraft>().AnyAsync(s=>s.CaptainId==actor.Id && s.PeriodFrom<=at && s.PeriodTo>at,ct))
            throw new AppFault(409,"state_conflict","تعذر تسجيل وقت التأكيد الصحيح. لم يُحفظ شيء؛ أعد المحاولة بعد قليل");
        await tx.CommitAsync(ct);
        return Receipt(trip);
    }
    private static TripCashConfirmation Receipt(TripLifecycle trip)=>
        new(trip.Id,new Money(trip.AmountDueMinor!.Value,"YER"),trip.CashConfirmedAt!.Value);
    private void CheckSession(LoginSession s)
    {
        var now=clock.GetUtcNow();
        if(s.RevokedAt is not null || s.UsedAt is not null || s.CreatedAt>now || s.AccessExpiresAt<=now)throw InvalidSession();
    }
    private static AppFault InvalidSession()=>new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
}
