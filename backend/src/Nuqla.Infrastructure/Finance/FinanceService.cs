using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Application.Identity;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Finance;

/// <summary>Internal payable ledger and payout workflow. Lock order:
/// payments -> finance -> account/session. All withdrawal reservations,
/// approval and confirmed payout outcomes share the finance fence.</summary>
public sealed class FinanceService(NuqlaDbContext db,TimeProvider clock,IFinanceAuthority authority)
{
    public const string LockKey="finance:payables";
    public sealed record Balance(decimal Earned,decimal Reserved,decimal Paid,decimal Fees,decimal Available);
    public sealed record EarningReceipt(Guid Id,Guid PaymentId,long Gross,long Commission,long Net);
    public sealed record WithdrawalReceipt(Guid Id,long Amount,long Fee,WithdrawalStatus Status,long Version);

    /// <summary>Marks an earning recorded by the capture of the fare itself, not by a staff member.</summary>
    public static readonly Guid CapturePolicy=Guid.Parse("0f6c2a8e-5d41-4b7a-9e3c-7a2d1c5e0a01");

    /// <summary>Kept for staff: a payment whose earning was recorded when it was captured answers with that
    /// same receipt and changes nothing. Otherwise the reconciled, final collection is recorded as before.</summary>
    public async Task<EarningReceipt> RecordEarningAsync(AuthenticatedActor actor,Guid paymentId,CancellationToken ct)
    {
        Validate(actor,"control",paymentId);RequireClean();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey,ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({LockKey},0))",ct);
        var login=await RequireSession(actor,ct);
        var proof=await authority.ReadEarningAsync(actor,paymentId,ct);
        if(proof is null || proof.PaymentId!=paymentId || proof.EvidenceId==Guid.Empty || proof.PolicyId==Guid.Empty ||
            proof.ProviderId==Guid.Empty || !proof.FinalAndNonReversible || proof.Currency!="YER" || proof.CollectedMinor<=0)
            throw Conflict();
        var prior=await db.Set<CaptainEarning>().AsNoTracking().SingleOrDefaultAsync(e=>e.PaymentId==paymentId,ct);
        if(prior is not null && prior.PolicyId==CapturePolicy)
        {
            var captured=await db.Set<PaymentOperation>().AsNoTracking().SingleAsync(p=>p.Id==paymentId,ct);
            if(captured.ProviderId!=proof.ProviderId || captured.AmountMinor!=proof.CollectedMinor) throw Conflict();
            CheckSession(login);return Result(prior);
        }
        var payment=await db.Set<PaymentOperation>().AsNoTracking().SingleOrDefaultAsync(p=>p.Id==paymentId,ct);
        if(payment is null || payment.Kind!=PaymentKind.Fare || payment.Status!=PaymentStatus.Succeeded ||
            payment.ProviderId!=proof.ProviderId || payment.AmountMinor!=proof.CollectedMinor ||
            !await db.Set<PaymentEventReceipt>().AnyAsync(e=>e.OperationId==paymentId &&
                e.ProviderId==payment.ProviderId && e.Result==PaymentStatus.Succeeded,ct) ||
            await db.Set<PaymentOperation>().AnyAsync(p=>p.ParentId==paymentId && p.Status!=PaymentStatus.Failed,ct))
            throw Conflict();
        var trip=await db.Set<TripLifecycle>().AsNoTracking().SingleOrDefaultAsync(t=>t.Id==payment.TripId,ct);
        if(trip is null || trip.Status!=TripLifecycleStatus.Completed || trip.RiderId!=payment.RiderId ||
            trip.CaptainId is not {} captain || trip.FinalFareMinor!=payment.AmountMinor ||
            trip.FinalCommissionMinor is null || captain==actor.Id)
            throw Conflict();
        if(prior is not null)
        {
            if(prior.EvidenceId!=proof.EvidenceId || prior.PolicyId!=proof.PolicyId) throw Conflict();
            CheckSession(login);return Result(prior);
        }
        if(await db.Set<CaptainEarning>().AnyAsync(e=>e.EvidenceId==proof.EvidenceId || e.TripId==trip.Id,ct)) throw Conflict();
        CheckSession(login);
        var earning=Earning(payment,trip,proof.EvidenceId,proof.PolicyId,actor.Id,clock.GetUtcNow());
        db.Add(earning);await tx.CommitAsync(ct);return Result(earning);
    }

    /// <summary>Records the captain's earning and the company's commission in the transaction that captures the
    /// fare, under the payment lock the caller holds. Exactly once per payment: a repeat finds the earning and
    /// adds nothing, and the unique payment, trip and evidence keys refuse a second row from a race.</summary>
    internal static async Task RecordOnCaptureAsync(NuqlaDbContext db,PaymentOperation payment,DateTimeOffset now,CancellationToken ct)
    {
        if(db.Database.CurrentTransaction is null) throw new InvalidOperationException("An earning requires the capture's transaction.");
        if(payment.Kind!=PaymentKind.Fare || payment.Status!=PaymentStatus.Succeeded)
            throw new InvalidOperationException("Only a captured fare is revenue.");
        // Lock order payments -> wallet -> finance: no finance holder takes the wallet lock.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({LockKey},0))",ct);
        if(await db.Set<CaptainEarning>().AnyAsync(e=>e.PaymentId==payment.Id,ct)) return;
        var trip=await db.Set<TripLifecycle>().AsNoTracking().SingleAsync(t=>t.Id==payment.TripId,ct);
        if(trip.Status!=TripLifecycleStatus.Completed || trip.RiderId!=payment.RiderId || trip.CaptainId is null ||
            trip.FinalCommissionMinor is null || trip.AmountDueMinor!=payment.AmountMinor)
            throw new InvalidOperationException("The captured fare does not match its trip.");
        db.Add(Earning(payment,trip,payment.EvidenceId,CapturePolicy,payment.RiderId,now));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The one rule for both paths: the trip's final fare, its commission and the captain's share of it.
    /// A coupon the company bears is not part of the earning; reports take it from the company's commission.</summary>
    private static CaptainEarning Earning(PaymentOperation payment,TripLifecycle trip,Guid evidence,Guid policy,Guid recordedBy,DateTimeOffset now)=>
        new(payment.Id,trip.Id,trip.CaptainId!.Value,evidence,policy,recordedBy,trip.FinalFareMinor!.Value,trip.FinalCommissionMinor!.Value,now);

    public async Task<Balance> ReadAsync(AuthenticatedActor actor,CancellationToken ct)
    {
        Validate(actor,"captain",actor.Id);RequireClean();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(LockKey,ct);
        var login=await RequireSession(actor,ct);
        var result=await ReadBalance(actor.Id,ct);
        CheckSession(login);return result;
    }

    public async Task<WithdrawalReceipt> RequestAsync(AuthenticatedActor actor,Guid reference,CancellationToken ct)
    {
        Validate(actor,"captain",reference);RequireClean();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(LockKey,ct);
        var login=await RequireSession(actor,ct);
        var proof=await authority.ReadWithdrawalAsync(actor,reference,ct);
        if(proof is null || proof.ReferenceId!=reference || proof.CaptainId!=actor.Id ||
            proof.EvidenceId==Guid.Empty || proof.PayoutMethodId==Guid.Empty || proof.Currency!="YER" ||
            proof.AmountMinor<=0 || proof.FeeMinor<0 || proof.FeeMinor>=proof.AmountMinor) throw Conflict();
        var prior=await db.Set<CaptainWithdrawal>().AsNoTracking().SingleOrDefaultAsync(w=>w.ReferenceId==reference,ct);
        if(prior is not null)
        {
            if(prior.CaptainId!=actor.Id || prior.PayoutMethodId!=proof.PayoutMethodId ||
                prior.AmountMinor!=proof.AmountMinor || prior.FeeMinor!=proof.FeeMinor ||
                !await db.Set<WithdrawalAudit>().AnyAsync(a=>a.WithdrawalId==prior.Id && a.Version==1 &&
                    a.EvidenceId==proof.EvidenceId,ct)) throw Conflict();
            CheckSession(login);return Result(prior);
        }
        if(await db.Set<WithdrawalAudit>().AnyAsync(a=>a.EvidenceId==proof.EvidenceId,ct) ||
            (await ReadBalance(actor.Id,ct)).Available<proof.AmountMinor) throw Conflict();
        CheckSession(login);
        var withdrawal=new CaptainWithdrawal(reference,actor.Id,proof.PayoutMethodId,proof.AmountMinor,
            proof.FeeMinor,clock.GetUtcNow());
        db.Add(withdrawal);db.Add(new WithdrawalAudit(withdrawal,proof.EvidenceId,actor.Id));
        await tx.CommitAsync(ct);return Result(withdrawal);
    }

    public async Task<WithdrawalReceipt> TransitionAsync(AuthenticatedActor actor,Guid id,long version,
        WithdrawalStatus next,CancellationToken ct)
    {
        Validate(actor,"control",id);RequireClean();
        if(version<1 || next==WithdrawalStatus.Pending || !Enum.IsDefined(next)) throw AppFault.Invalid("قرار السحب غير صالح");
        await using var tx=await new EfUnitOfWork(db).BeginAsync(LockKey,ct);
        var login=await RequireSession(actor,ct);
        var withdrawal=await db.Set<CaptainWithdrawal>().SingleOrDefaultAsync(w=>w.Id==id,ct)??throw AppFault.Missing();
        if(withdrawal.CaptainId==actor.Id) throw AppFault.Forbidden();
        var proof=await authority.ReadTransitionAsync(actor,id,version,next,ct);
        if(proof is null || proof.WithdrawalId!=id || proof.Version!=version || proof.Status!=next ||
            proof.EvidenceId==Guid.Empty || proof.PayoutMethodId!=withdrawal.PayoutMethodId ||
            proof.AmountMinor!=withdrawal.AmountMinor || proof.FeeMinor!=withdrawal.FeeMinor ||
            proof.Currency!="YER") throw Conflict();
        var replay=await db.Set<WithdrawalAudit>().AsNoTracking().SingleOrDefaultAsync(a=>a.EvidenceId==proof.EvidenceId,ct);
        if(replay is not null)
        {
            if(replay.WithdrawalId!=id || replay.Version-1!=version || replay.Status!=next ||
                replay.ActorId!=actor.Id || withdrawal.Version!=replay.Version) throw Conflict();
            CheckSession(login);return Result(withdrawal);
        }
        if(withdrawal.Version!=version) throw AppFault.Version();
        try { withdrawal.Transition(version,next,clock.GetUtcNow()); }
        catch(InvalidOperationException){throw Conflict();}
        CheckSession(login);
        db.Add(new WithdrawalAudit(withdrawal,proof.EvidenceId,actor.Id));
        await tx.CommitAsync(ct);return Result(withdrawal);
    }

    private async Task<Balance> ReadBalance(Guid captain,CancellationToken ct)
    {
        var earned=await db.Set<CaptainEarning>().Where(e=>e.CaptainId==captain).SumAsync(e=>(decimal)e.NetMinor,ct);
        var withdrawals=db.Set<CaptainWithdrawal>().Where(w=>w.CaptainId==captain);
        var reserved=await withdrawals.Where(w=>w.Status==WithdrawalStatus.Pending ||
            w.Status==WithdrawalStatus.Approved || w.Status==WithdrawalStatus.Processing).SumAsync(w=>(decimal)w.AmountMinor,ct);
        var paid=await withdrawals.Where(w=>w.Status==WithdrawalStatus.Succeeded).SumAsync(w=>(decimal)w.AmountMinor-w.FeeMinor,ct);
        var fees=await withdrawals.Where(w=>w.Status==WithdrawalStatus.Succeeded).SumAsync(w=>(decimal)w.FeeMinor,ct);
        var available=earned-reserved-paid-fees;
        if(available<0) throw new InvalidOperationException("Payables reconciliation failed.");
        return new(earned,reserved,paid,fees,available);
    }
    private void RequireClean()
    {
        if(db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Finance owns a clean transaction.");
        db.ChangeTracker.Clear();
    }
    private static void Validate(AuthenticatedActor actor,string role,Guid resource)
    {
        if(actor.Role!=role || actor.Id==Guid.Empty || actor.SessionId==Guid.Empty) throw AppFault.Forbidden();
        if(resource==Guid.Empty) throw AppFault.Invalid("مرجع مالي غير صالح");
    }
    private async Task<LoginSession> RequireSession(AuthenticatedActor actor,CancellationToken ct)
    {
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var account=accounts.SingleOrDefault();var login=sessions.SingleOrDefault();
        if(account is null || account.Role!=actor.Role || account.Status!="active" || login is null) throw InvalidSession();
        CheckSession(login);return login;
    }
    private void CheckSession(LoginSession login)
    {
        var now=clock.GetUtcNow();
        if(login.RevokedAt is not null || login.UsedAt is not null || login.CreatedAt>now || login.AccessExpiresAt<=now)
            throw InvalidSession();
    }
    private static AppFault InvalidSession()=>new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
    private static AppFault Conflict()=>new(409,"state_conflict","السياسة أو الدليل المالي أو الرصيد غير صالح");
    private static EarningReceipt Result(CaptainEarning e)=>new(e.Id,e.PaymentId,e.GrossMinor,e.CommissionMinor,e.NetMinor);
    private static WithdrawalReceipt Result(CaptainWithdrawal w)=>new(w.Id,w.AmountMinor,w.FeeMinor,w.Status,w.Version);
}
