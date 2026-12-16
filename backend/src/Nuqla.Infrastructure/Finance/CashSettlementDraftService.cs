using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Finance;

/// <summary>Internal explicitly configured draft generation plus scoped read.
/// A closed period, persisted cash confirmations and exact membership are
/// captured together. No public draft-create or direct approve/pay command.</summary>
public sealed class CashSettlementDraftService(NuqlaDbContext db,TimeProvider clock,CashSettlementPolicy policy)
{
    public async Task<Settlement> PrepareAsync(Guid captain,DateTimeOffset from,DateTimeOffset to,CancellationToken ct)
    {
        policy.Validate();
        from=Persisted(from);to=Persisted(to);
        if(captain==Guid.Empty||from>=to||to>clock.GetUtcNow()||to-from>TimeSpan.FromDays(31))
            throw AppFault.Invalid("فترة التسوية المغلقة غير صالحة");
        Clean();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey,ct);
        await FinanceLock(ct);
        if(!await db.Set<UserAccount>().AnyAsync(a=>a.Id==captain&&a.Role=="captain",ct))throw AppFault.Missing();
        var overlap=await db.Set<CashSettlementDraft>().AsNoTracking().Where(s=>s.CaptainId==captain&&
            s.PeriodFrom<to&&s.PeriodTo>from).ToListAsync(ct);
        if(overlap.Count!=0)
        {
            if(overlap.Count!=1||overlap[0].PeriodFrom!=from||overlap[0].PeriodTo!=to||
                overlap[0].PolicyId!=policy.Id||overlap[0].PolicyVersion!=policy.Version)
                throw Conflict();
            return await ProjectAsync(overlap[0],ct);
        }
        var rows=await db.Set<TripLifecycle>().AsNoTracking().Where(t=>t.CaptainId==captain&&
            t.Status==TripLifecycleStatus.Completed&&t.PaymentMethodId==InitialCashPolicy.MethodId&&
            t.CashConfirmedAt>=from&&t.CashConfirmedAt<to).OrderBy(t=>t.Id)
            .Take(policy.MaximumTrips+1).ToListAsync(ct);
        if(rows.Count==0||rows.Count>policy.MaximumTrips)throw Conflict();
        var ids=rows.Select(t=>t.Id).ToArray();
        if(rows.Any(t=>t.FinalFareMinor is not >0||t.FinalCommissionMinor is null||
            t.FinalCommissionMinor<0||t.FinalCommissionMinor>t.FinalFareMinor||
            t.CompletedAt is null||t.CashConfirmedAt<t.CompletedAt||t.CashConfirmationKeyHash is null||
            t.CashConfirmationRequestVersion is null)||
            await db.Set<CashSettlementLine>().AnyAsync(l=>ids.Contains(l.TripId),ct)||
            await db.Set<PaymentOperation>().AnyAsync(p=>ids.Contains(p.TripId)&&p.Kind==PaymentKind.Fare&&p.Status!=PaymentStatus.Failed,ct)||
            await db.Set<CaptainEarning>().AnyAsync(e=>ids.Contains(e.TripId),ct))
            throw Conflict();
        var draft=new CashSettlementDraft(captain,policy.Id,policy.Version,from,to,Persisted(clock.GetUtcNow()),
            rows.Sum(t=>t.FinalFareMinor!.Value),rows.Sum(t=>t.FinalCommissionMinor!.Value),rows.Count);
        db.Add(draft);
        foreach(var trip in rows)
            db.Add(new CashSettlementLine(draft,trip.Id,captain,trip.FinalFareMinor!.Value,
                trip.FinalCommissionMinor!.Value,trip.CashConfirmedAt!.Value));
        await tx.CommitAsync(ct);
        return Wire(draft);
    }

    public async Task<Settlement> GetAsync(AuthenticatedActor actor,Guid id,CancellationToken ct)
    {
        if(actor.Role is not ("captain" or "control")||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)
            throw AppFault.Forbidden();
        if(id==Guid.Empty)throw AppFault.Invalid("معرف التسوية غير صالح");
        Clean();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey,ct);
        await FinanceLock(ct);
        if(actor.Role=="control")
            await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,"fin-01.getSettlement","settlement",id,ct);
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var session=sessions.SingleOrDefault();
        if(accounts.SingleOrDefault() is not {Status:"active"} account||account.Role!=actor.Role||session is null)
            throw InvalidSession();
        CheckSession(session);
        var draft=await db.Set<CashSettlementDraft>().AsNoTracking().SingleOrDefaultAsync(s=>s.Id==id&&
            (actor.Role=="control"||s.CaptainId==actor.Id),ct)??throw AppFault.Missing();
        var result=await ProjectAsync(draft,ct);
        CheckSession(session);
        return result;
    }
    public async Task<SettlementPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,CancellationToken ct)
    {
        if(actor.Role is not ("captain" or "control")||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)
            throw AppFault.Forbidden();
        var after=ScopedCashFinanceRead.Cursor(cursor,limit);
        Clean();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey,ct);
        await FinanceLock(ct);
        const string permission="fin-01.listSettlements";
        var session=await ScopedCashFinanceRead.SessionAsync(db,clock,actor,permission,ct);
        var query=db.Set<CashSettlementDraft>().AsNoTracking();
        if(actor.Role=="captain")query=query.Where(d=>d.CaptainId==actor.Id);
        else
        {
            var grants=ScopedCashFinanceRead.Grants(db,actor,permission,"settlement",clock.GetUtcNow());
            query=query.Where(d=>grants.Contains(d.Id));
        }
        if(after is {} previous&&!await query.AnyAsync(d=>d.Id==previous,ct))
            throw AppFault.Invalid("مؤشر الصفحة غير صالح");
        var page=await query.Where(d=>after==null||d.Id.CompareTo(after.Value)>0)
            .OrderBy(d=>d.Id).Take(limit+1).ToListAsync(ct);
        if(actor.Role=="control")
        {
            var authorization=new PostgresResourceAuthorization(db,clock);
            if(after is {} id)await authorization.RequireAsync(actor,permission,"settlement",id,ct);
            foreach(var d in page)await authorization.RequireAsync(actor,permission,"settlement",d.Id,ct);
        }
        var items=new List<Settlement>();
        foreach(var d in page.Take(limit))items.Add(await ProjectAsync(d,ct));
        ScopedCashFinanceRead.Check(clock,session);
        return new(items,page.Count>limit?page[limit-1].Id.ToString("N"):null);
    }

    internal async Task<Settlement> ProjectAsync(CashSettlementDraft draft,CancellationToken ct)
    {
        // Replay/read verifies exact membership against durable trip evidence,
        // not merely the stored header sums.
        var lines=await (from line in db.Set<CashSettlementLine>().AsNoTracking()
            join trip in db.Set<TripLifecycle>().AsNoTracking() on line.TripId equals trip.Id
            where line.SettlementId==draft.Id
            select new {Line=line,Trip=trip}).Take(draft.TripCount+1).ToListAsync(ct);
        if(lines.Count!=draft.TripCount||lines.Sum(x=>x.Line.GrossMinor)!=draft.GrossMinor||
            lines.Sum(x=>x.Line.CommissionMinor)!=draft.CommissionMinor||
            lines.Any(x=>x.Line.CaptainId!=draft.CaptainId||x.Trip.CaptainId!=draft.CaptainId||
                x.Trip.Status!=TripLifecycleStatus.Completed||x.Trip.PaymentMethodId!=InitialCashPolicy.MethodId||
                x.Line.ConfirmedAt<draft.PeriodFrom||x.Line.ConfirmedAt>=draft.PeriodTo||
                x.Trip.CashConfirmedAt!=x.Line.ConfirmedAt||x.Trip.FinalFareMinor!=x.Line.GrossMinor||
                x.Trip.FinalCommissionMinor!=x.Line.CommissionMinor))
            throw Conflict();
        var approved=await db.Set<CashSettlementApprovalDecision>().AnyAsync(x=>x.SettlementId==draft.Id&&x.Approved,ct);
        return Wire(draft,approved);
    }
    private static Settlement Wire(CashSettlementDraft d,bool approved=false)=>new(d.Id,d.CaptainId,
        new(d.GrossMinor,"YER"),new(d.CommissionMinor,"YER"),new(d.NetMinor,"YER"),approved?"approved":"pending",approved?2:1,
        new(d.GrossMinor,"YER"),d.PeriodFrom,d.PeriodTo,"NU-S-"+d.Id.ToString("N"));
    private Task FinanceLock(CancellationToken ct)=>db.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(hashtextextended({FinanceService.LockKey},0))",ct);
    private void Clean()
    {
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Settlement owns clean transaction.");
        db.ChangeTracker.Clear();
    }
    private void CheckSession(LoginSession s)
    {
        var now=clock.GetUtcNow();
        if(s.CreatedAt>now||s.AccessExpiresAt<=now||s.RevokedAt is not null||s.UsedAt is not null)throw InvalidSession();
    }
    private static DateTimeOffset Persisted(DateTimeOffset at)=>new(at.UtcTicks-at.UtcTicks%10,TimeSpan.Zero);
    private static AppFault Conflict()=>new(409,"state_conflict","فترة التسوية أو أدلة التحصيل غير متطابقة");
    private static AppFault InvalidSession()=>new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
}
