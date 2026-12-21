using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Payments;
using Nuqla.Infrastructure.Dispatch;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Finance;

/// <summary>Actual captain earnings reporting, not a withdrawal balance.
/// Consistent fleet/payment/finance fences; only attested completed cash and
/// electronic fares whose capture recorded an earning.
/// An unobserved duty interval is not silently reported as zero minutes.</summary>
public sealed class CashEarningsService(NuqlaDbContext db,TimeProvider clock,CashEarningsPolicy policy)
{
    private static readonly TimeSpan YemenOffset=TimeSpan.FromHours(3);

    public sealed class DayTotals
    {
        public decimal Gross {get;set;}
        public decimal Commission {get;set;}
        public long Trips {get;set;}
        public long Invalid {get;set;}
    }

    public async Task<Earnings> ReadAsync(AuthenticatedActor actor,DateTimeOffset? from,DateTimeOffset? to,CancellationToken ct)
    {
        policy.Validate();
        if(actor.Role!="captain"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Earnings owns a clean transaction.");
        if((from is null)!=(to is null))throw AppFault.Invalid("حدد بداية ونهاية الفترة معًا");
        var end=Normalize(to??clock.GetUtcNow());
        var begin=Normalize(from??end.AddDays(-policy.DefaultDays));
        if(begin>=end||end>clock.GetUtcNow()||end-begin>TimeSpan.FromDays(31))
            throw AppFault.Invalid("الفترة المالية غير صالحة");
        // Established payment -> finance order. Fleet writers never acquire
        // these locks while holding fleet. No trip lock is acquired here.
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({PaymentService.LockKey},0))",ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({FinanceService.LockKey},0))",ct);
        var expires=await new PostgresDispatchAcceptanceFence(db,clock).LockLiveCaptainAsync(actor,ct);
        var first=await db.Set<DutyObservation>().Where(x=>x.CaptainId==actor.Id&&x.ObservedAt<end)
            .MinAsync(x=>(DateTimeOffset?)x.ObservedAt,ct);
        // For the default period only, disclose the actual covered start
        // in the response. Never silently truncate an explicit requested window.
        if(first is null)throw Coverage();
        if(begin<first.Value)
        {
            if(from is not null)throw Coverage();
            begin=first.Value;
        }
        if(begin>=end)throw Coverage();
        var history=new DutyHistoryReader(db,clock);
        var daily=new List<DailyEarnings>();
        decimal gross=0,commission=0,seconds=0;
        long trips=0;
        for(var cursor=begin;cursor<end;)
        {
            var local=cursor.ToOffset(YemenOffset);
            var midnight=new DateTimeOffset(local.Date.AddDays(1),YemenOffset).ToUniversalTime();
            var next=midnight<end?midnight:end;
            var observed=await history.ReadUnderFleetLockAsync(actor.Id,cursor,next,policy.PresenceLimit,ct);
            if(!observed.FullWindowKnown)throw Coverage();
            var cash=await db.Database.SqlQuery<DayTotals>($"""
                SELECT COALESCE(SUM(t."FinalFareMinor"),0)::numeric AS "Gross",
                    COALESCE(SUM(t."FinalCommissionMinor"),0)::numeric AS "Commission",
                    COUNT(*) AS "Trips",
                    COUNT(*) FILTER (WHERE t."FinalFareMinor" IS NULL OR t."FinalCommissionMinor" IS NULL
                        OR t."FinalFareMinor"<=0 OR t."FinalCommissionMinor"<0 OR t."FinalCommissionMinor">t."FinalFareMinor"
                        OR t."CashConfirmationKeyHash" IS NULL OR t."CashConfirmationRequestVersion" IS NULL
                        OR t."CashConfirmedAt"<t."CompletedAt"
                        OR EXISTS(SELECT 1 FROM payments.operations p WHERE p."TripId"=t."Id"
                            AND p."Kind"='Fare' AND p."Status"<>'Failed')
                        OR EXISTS(SELECT 1 FROM finance.earnings e WHERE e."TripId"=t."Id")) AS "Invalid"
                FROM trips.trips t WHERE t."CaptainId"={actor.Id} AND t."Status"='Completed'
                    AND t."PaymentMethodId"={InitialCashPolicy.MethodId}
                    AND t."CashConfirmedAt">={cursor} AND t."CashConfirmedAt"<{next}
                """).SingleAsync(ct);
            // An electronic fare counts from its capture, when its earning was recorded.
            var paid=await db.Database.SqlQuery<DayTotals>($"""
                SELECT COALESCE(SUM(e."GrossMinor"),0)::numeric AS "Gross",
                    COALESCE(SUM(e."CommissionMinor"),0)::numeric AS "Commission",
                    COUNT(*) AS "Trips",
                    COUNT(*) FILTER (WHERE t."Id" IS NULL OR t."CaptainId" IS DISTINCT FROM e."CaptainId"
                        OR t."FinalFareMinor" IS DISTINCT FROM e."GrossMinor"
                        OR t."FinalCommissionMinor" IS DISTINCT FROM e."CommissionMinor"
                        OR t."CashConfirmedAt" IS NOT NULL) AS "Invalid"
                FROM finance.earnings e LEFT JOIN trips.trips t ON t."Id"=e."TripId"
                WHERE e."CaptainId"={actor.Id} AND e."RecordedAt">={cursor} AND e."RecordedAt"<{next}
                """).SingleAsync(ct);
            if(cash.Invalid!=0||paid.Invalid!=0)throw new AppFault(409,"state_conflict","سجل التحصيل النقدي يحتاج مطابقة");
            gross+=cash.Gross+paid.Gross;commission+=cash.Commission+paid.Commission;trips=checked(trips+cash.Trips+paid.Trips);
            seconds+=observed.ObservedOnlineSeconds;
            daily.Add(new(local.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
                new(checked((long)(cash.Gross+paid.Gross-cash.Commission-paid.Commission)),"YER"),checked((int)(cash.Trips+paid.Trips)),
                checked((int)decimal.Floor(observed.ObservedOnlineSeconds/60))));
            cursor=next;
        }
        if(clock.GetUtcNow()>=expires)throw new AppFault(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
        return new(new(checked((long)gross),"YER"),new(checked((long)commission),"YER"),
            new(checked((long)(gross-commission)),"YER"),checked((int)trips),
            checked((int)decimal.Floor(seconds/60)),daily,begin,end);
    }
    private static DateTimeOffset Normalize(DateTimeOffset at)=>new(at.UtcTicks-at.UtcTicks%10,TimeSpan.Zero);
    private static AppFault Coverage()=>new(409,"state_conflict","سجل ساعات العمل لا يغطي الفترة المطلوبة");
}
