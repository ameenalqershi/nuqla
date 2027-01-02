using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Administration;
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
public sealed class CashSettlementDraftService(NuqlaDbContext db,TimeProvider clock,CashSettlementPolicy policy,CashCollectionChannels? channels=null,
    CashWeeklyGoal? goal=null,CashSettlementWeek? week=null,IServiceSettings? settings=null)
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
        var target=await settings.GoalAsync(goal,week,from,ct);
        CashSettlementDraft draft;
        // Sums are checked and the draft refuses an amount that does not fit; neither may wrap into a debt the other way.
        try
        {
            draft=new CashSettlementDraft(captain,policy.Id,policy.Version,from,to,Persisted(clock.GetUtcNow()),
                rows.Sum(t=>t.FinalFareMinor!.Value),rows.Sum(t=>t.FinalCommissionMinor!.Value),rows.Count,
                rows.Sum(t=>t.AppliedDiscountMinor),target?.Earned(from,to,rows.Count)??0);
        }
        catch(Exception e) when (e is OverflowException or ArgumentException)
        {
            throw new AppFault(409,"state_conflict","مبالغ فترة التسوية خارج النطاق المسموح؛ راجعها مع الإدارة المالية");
        }
        db.Add(draft);
        foreach(var trip in rows)
            db.Add(new CashSettlementLine(draft,trip.Id,captain,trip.FinalFareMinor!.Value,
                trip.FinalCommissionMinor!.Value,trip.CashConfirmedAt!.Value,trip.AppliedDiscountMinor));
        await db.SaveChangesAsync(ct);
        var result=await ProjectAsync(draft,ct);
        await tx.CommitAsync(ct);
        return result;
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
        var result=For(actor,await ProjectAsync(draft,ct));
        CheckSession(session);
        return result;
    }
    public Task<SettlementPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,CancellationToken ct)=>
        ListAsync(actor,cursor,limit,null,null,ct);

    /// <summary>Newest period first, optionally of one status or one captain.</summary>
    public async Task<SettlementPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,string? status,Guid? captainId,CancellationToken ct)
    {
        if(status is not (null or "pending" or "approved" or "paid" or "unpaid")||captainId==Guid.Empty)throw AppFault.Invalid("تصفية التسويات غير صالحة");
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
        DateTimeOffset end=default;
        if(after is {} previous)
            end=await query.Where(d=>d.Id==previous).Select(d=>(DateTimeOffset?)d.PeriodTo).SingleOrDefaultAsync(ct)
                ??throw AppFault.Invalid("مؤشر الصفحة غير صالح");
        // The cursor itself may have changed status since it was shown, so it is checked before the filter.
        var paid=db.Set<CashRemittance>();
        var approvals=db.Set<CashSettlementApprovalDecision>().Where(x=>x.Approved);
        var page=await query.Where(d=>(captainId==null||d.CaptainId==captainId)&&(status==null||
                status=="paid"&&paid.Any(r=>r.SettlementId==d.Id)||
                status=="unpaid"&&!paid.Any(r=>r.SettlementId==d.Id)||
                status=="approved"&&approvals.Any(x=>x.SettlementId==d.Id)&&!paid.Any(r=>r.SettlementId==d.Id)||
                status=="pending"&&!approvals.Any(x=>x.SettlementId==d.Id)))
            .Where(d=>after==null||d.PeriodTo<end||d.PeriodTo==end&&d.Id.CompareTo(after.Value)>0)
            .OrderByDescending(d=>d.PeriodTo).ThenBy(d=>d.Id).Take(limit+1).ToListAsync(ct);
        if(actor.Role=="control")
        {
            var authorization=new PostgresResourceAuthorization(db,clock);
            if(after is {} id)await authorization.RequireAsync(actor,permission,"settlement",id,ct);
            foreach(var d in page)await authorization.RequireAsync(actor,permission,"settlement",d.Id,ct);
        }
        var items=new List<Settlement>();
        foreach(var d in page.Take(limit))items.Add(For(actor,await ProjectAsync(d,ct,complete:actor.Role=="captain")));
        ScopedCashFinanceRead.Check(clock,session);
        return new(items,page.Count>limit?page[limit-1].Id.ToString("N"):null);
    }

    /// <param name="complete">False only for the staff list, where one captain's incomplete settlement must not
    /// hide everyone else's. Opening, approving or collecting that settlement is still refused.</param>
    internal async Task<Settlement> ProjectAsync(CashSettlementDraft draft,CancellationToken ct,bool complete=true)
    {
        // Replay/read verifies exact membership against durable trip evidence,
        // not merely the stored header sums.
        var lines=await (from line in db.Set<CashSettlementLine>().AsNoTracking()
            join trip in db.Set<TripLifecycle>().AsNoTracking() on line.TripId equals trip.Id
            where line.SettlementId==draft.Id
            select new {Line=line,Trip=trip}).Take(draft.TripCount+1).ToListAsync(ct);
        if(lines.Count!=draft.TripCount||lines.Sum(x=>x.Line.GrossMinor)!=draft.GrossMinor||
            lines.Sum(x=>x.Line.CommissionMinor)!=draft.CommissionMinor||
            lines.Sum(x=>x.Line.DiscountMinor)!=draft.DiscountMinor||
            lines.Any(x=>x.Line.CaptainId!=draft.CaptainId||x.Trip.CaptainId!=draft.CaptainId||
                x.Trip.Status!=TripLifecycleStatus.Completed||x.Trip.PaymentMethodId!=InitialCashPolicy.MethodId||
                x.Line.ConfirmedAt<draft.PeriodFrom||x.Line.ConfirmedAt>=draft.PeriodTo||
                x.Trip.CashConfirmedAt!=x.Line.ConfirmedAt||x.Trip.FinalFareMinor!=x.Line.GrossMinor||
                x.Trip.FinalCommissionMinor!=x.Line.CommissionMinor||
                x.Trip.AppliedDiscountMinor!=x.Line.DiscountMinor))
            throw Conflict();
        // The lines agree with the totals, but the totals are only right if no trip of the period is missing.
        if(complete&&await db.Set<TripLifecycle>().AnyAsync(t=>t.CaptainId==draft.CaptainId&&
            t.Status==TripLifecycleStatus.Completed&&t.PaymentMethodId==InitialCashPolicy.MethodId&&
            t.CashConfirmedAt>=draft.PeriodFrom&&t.CashConfirmedAt<draft.PeriodTo&&
            !db.Set<CashSettlementLine>().Any(l=>l.TripId==t.Id&&l.SettlementId==draft.Id),ct))
            throw new AppFault(409,"state_conflict","هذه التسوية غير مكتملة: رحلة نقدية من فترتها لم تُضف إليها. راجع الإدارة المالية");
        var approved=await db.Set<CashSettlementApprovalDecision>().AnyAsync(x=>x.SettlementId==draft.Id&&x.Approved,ct);
        var name=await db.Set<UserAccount>().AsNoTracking().Where(a=>a.Id==draft.CaptainId).Select(a=>a.FullName).SingleAsync(ct);
        var paid=await db.Set<CashRemittance>().AsNoTracking().SingleOrDefaultAsync(r=>r.SettlementId==draft.Id,ct);
        var now=clock.GetUtcNow();
        // Only an approved amount may be paid.
        var pay=approved&&paid is null&&draft.DueMinor>=0?await settings.ChannelsAsync(channels,ct):[];
        var waiting=approved?null:await db.Set<CashSettlementApproval>().AsNoTracking().SingleOrDefaultAsync(p=>p.SettlementId==draft.Id&&p.ExpiresAt>now&&
            !db.Set<CashSettlementApprovalDecision>().Any(d=>d.ApprovalId==p.Id),ct);
        return new(draft.Id,draft.CaptainId,new(draft.GrossMinor,"YER"),new(draft.CommissionMinor,"YER"),new(draft.NetMinor,"YER"),
            paid is not null?"paid":approved?"approved":"pending",paid is not null?3:approved?2:1,
            // The captain holds what riders paid: the fares less their coupon discounts.
            new(draft.GrossMinor-draft.DiscountMinor,"YER"),draft.PeriodFrom,draft.PeriodTo,"NU-S-"+draft.Id.ToString("N"),
            CaptainName:string.IsNullOrWhiteSpace(name)?null:name,CollectionMethod:paid?.Method,ExternalReference:paid?.Reference,
            PaidAt:paid?.RecordedAt,PendingApproval:waiting is null?null:CashSettlementApprovalService.Wire(waiting,null),
            CollectionChannels:pay.Count>0?pay:null,
            Discount:new(draft.DiscountMinor,"YER"),Bonus:new(draft.BonusMinor,"YER"),Due:new(Math.Abs(draft.DueMinor),"YER"),DueTo:draft.DueMinor<0?"captain":"company");
    }
    // Which staff member asked for the approval is not the captain's concern.
    private static Settlement For(AuthenticatedActor actor,Settlement value)=>actor.Role=="captain"?value with{PendingApproval=null}:value;

    /// <summary>Records that the captain paid the commission of an approved settlement. The
    /// same entry sent twice is answered once; a different one is refused.</summary>
    /// <summary>Records that the captain paid an approved settlement. The same key sent again returns
    /// the first answer and records nothing more; the same key with other data is refused.</summary>
    public async Task<Settlement> CollectAsync(AuthenticatedActor actor,Guid id,long version,string? key,SettlementDecision request,CancellationToken ct)
    {
        const string permission="fin-01.decideSettlement",operation="decideSettlement";
        if(actor.Role!="control"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        key=IdempotencyKeys.Require(key);
        var reference=request.ExternalReference?.Trim();
        if(id==Guid.Empty||request.Decision!="approve"||request.ReasonCode is not null||request.PayoutMethodId is not null||
            request.CollectionMethod is not ("transfer" or "wallet" or "office")||!CashRemittance.IsReference(reference))
            throw AppFault.Invalid("أدخل طريقة السداد ورقم المرجع (3 أحرف على الأقل)");
        Clean();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey,ct);
        await FinanceLock(ct);
        var session=await ScopedCashFinanceRead.SessionAsync(db,clock,actor,permission,ct);
        await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,permission,"settlement",id,ct);
        var hash=IdempotencyKeys.Hash(new{id,version,request.Decision,request.CollectionMethod,ExternalReference=reference});
        var saved=await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(r=>r.ActorId==actor.Id&&r.OperationId==operation&&r.Key==key,ct);
        if(saved is not null)
            return saved.RequestHash==hash?System.Text.Json.JsonSerializer.Deserialize<Settlement>(saved.AnswerAt(clock.GetUtcNow()),ContractJson.CreateOptions())!
                :throw IdempotencyKeys.Reused();
        var draft=await db.Set<CashSettlementDraft>().AsNoTracking().SingleOrDefaultAsync(s=>s.Id==id,ct)??throw AppFault.Missing();
        var before=await ProjectAsync(draft,ct);
        if(before.Status=="paid")
            return before.CollectionMethod==request.CollectionMethod&&before.ExternalReference==reference&&version==2?before
                :throw new AppFault(409,"state_conflict","سُجّل سداد هذه التسوية من قبل");
        if(before.Version!=version)throw AppFault.Version();
        if(before.Status!="approved")throw new AppFault(409,"state_conflict","يلزم اعتماد التسوية قبل تسجيل السداد");
        // One transfer may cover several weeks of the same captain, never of two captains.
        if(await db.Set<CashRemittance>().AnyAsync(r=>r.Method==request.CollectionMethod&&r.Reference==reference&&r.CaptainId!=draft.CaptainId,ct))
            throw new AppFault(409,"state_conflict","رقم المرجع مسجّل لكابتن آخر");
        var now=Persisted(clock.GetUtcNow());
        db.Add(new CashRemittance(draft,actor.Id,request.CollectionMethod!,reference!,now));
        db.Add(new Nuqla.Domain.Authorization.AuditEntry(actor.Id,"settlement.collect","settlement",draft.Id,"approved",
            $"paid • {request.CollectionMethod} • {reference}",now));
        await new SettlementNotice(db).PaidAsync(draft,now,ct);
        await db.SaveChangesAsync(ct);
        var result=await ProjectAsync(draft,ct);
        db.IdempotencyRecords.Add(new IdempotencyRecord(actor.Id,operation,key,hash,200,
            System.Text.Json.JsonSerializer.Serialize(result,ContractJson.CreateOptions()),now,now.AddDays(30)));
        await db.SaveChangesAsync(ct);
        ScopedCashFinanceRead.Check(clock,session);
        await tx.CommitAsync(ct);
        return result;
    }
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
