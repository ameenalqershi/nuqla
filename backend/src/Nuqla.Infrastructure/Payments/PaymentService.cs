using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Payments;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Payments;

/// <summary>Internal reservation and verified confirmation. The payment fence
/// serializes charge/refund limits and event replay. No outbound charge call,
/// wallet credit, settlement, default provider or public endpoint.</summary>
public sealed class PaymentService(NuqlaDbContext db,TimeProvider clock,
    IPaymentAuthority authority,IPaymentEventVerifier verifier)
{
    public const string LockKey="payments:operations";
    public sealed record Receipt(Guid Id,PaymentKind Kind,PaymentStatus Status,long AmountMinor,long Version);

    public async Task<Receipt> ReserveAsync(AuthenticatedActor actor,PaymentKind kind,Guid reference,CancellationToken ct)
    {
        if (!Enum.IsDefined(kind) || reference==Guid.Empty) throw AppFault.Invalid("مرجع الدفع غير صالح");
        if (actor.Id==Guid.Empty || actor.SessionId==Guid.Empty ||
            actor.Role!=(kind==PaymentKind.Refund?"control":"rider")) throw AppFault.Forbidden();
        RequireClean();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(LockKey,ct);
        var login=await RequireSession(actor,ct);
        var proof=await authority.ReadApprovedAsync(actor,kind,reference,ct);
        if(proof is null || proof.Kind!=kind || proof.ReferenceId!=reference ||
            proof.EvidenceId==Guid.Empty || proof.ProviderId==Guid.Empty || proof.TripId==Guid.Empty ||
            proof.RiderId==Guid.Empty || proof.AmountMinor<=0 || proof.FeeMinor!=0 || proof.Currency!="YER" ||
            (kind!=PaymentKind.Refund && proof.RiderId!=actor.Id))
            throw Conflict();
        var prior=await db.Set<PaymentOperation>().AsNoTracking().SingleOrDefaultAsync(p=>p.Kind==kind && p.ReferenceId==reference,ct);
        if(prior is not null)
        {
            if(prior.EvidenceId!=proof.EvidenceId || prior.ProviderId!=proof.ProviderId ||
                prior.TripId!=proof.TripId || prior.RiderId!=proof.RiderId || prior.ParentId!=proof.ParentId ||
                prior.AmountMinor!=proof.AmountMinor) throw Conflict();
            CheckSession(login);
            return Result(prior);
        }
        if(await db.Set<PaymentOperation>().AnyAsync(p=>p.EvidenceId==proof.EvidenceId,ct)) throw Conflict();
        var trip=await db.Set<TripLifecycle>().AsNoTracking().SingleOrDefaultAsync(t=>t.Id==proof.TripId && t.RiderId==proof.RiderId,ct);
        if(trip is null || trip.Status!=TripLifecycleStatus.Completed || trip.FinalFareMinor is null) throw Conflict();
        // The initial operating policy collects cash directly. Do not create
        // an external fare charge for the same cash trip.
        if(kind==PaymentKind.Fare && trip.PaymentMethodId==InitialCashPolicy.MethodId) throw Conflict();
        if(kind==PaymentKind.Refund)
        {
            var parent=await db.Set<PaymentOperation>().AsNoTracking().SingleOrDefaultAsync(p=>p.Id==proof.ParentId,ct);
            if(parent is null || parent.Kind==PaymentKind.Refund || parent.Status!=PaymentStatus.Succeeded ||
                parent.ProviderId!=proof.ProviderId || parent.TripId!=trip.Id || parent.RiderId!=trip.RiderId)
                throw Conflict();
            // A finalized payable needs a distinct reversal/chargeback workflow.
            // This bounded policy does not permit silently refunding settled funds.
            if(await db.Set<Nuqla.Domain.Finance.CaptainEarning>().AnyAsync(e=>e.PaymentId==parent.Id,ct))
                throw Conflict();
            var reserved=await db.Set<PaymentOperation>().Where(p=>p.ParentId==parent.Id && p.Status!=PaymentStatus.Failed)
                .SumAsync(p=>(decimal)p.AmountMinor,ct);
            if(reserved+proof.AmountMinor>parent.AmountMinor) throw Conflict();
        }
        else
        {
            if(proof.ParentId is not null || (kind==PaymentKind.Fare && proof.AmountMinor!=trip.FinalFareMinor) ||
                await db.Set<PaymentOperation>().AnyAsync(p=>p.TripId==trip.Id && p.Kind==kind && p.Status!=PaymentStatus.Failed,ct))
                throw Conflict();
        }
        CheckSession(login);
        var p=PaymentOperation.Reserve(reference,proof.EvidenceId,proof.ProviderId,trip.Id,trip.RiderId,
            kind,proof.ParentId,proof.AmountMinor,clock.GetUtcNow());
        db.Add(p); await tx.CommitAsync(ct); return Result(p);
    }

    public async Task<Receipt> ConfirmAsync(Guid provider,ReadOnlyMemory<byte> body,
        ReadOnlyMemory<byte> signature,CancellationToken ct)
    {
        RequireClean();
        var evt=verifier.Verify(provider,body,signature,clock.GetUtcNow());
        if(evt.ProviderId!=provider || evt.Currency!="YER" || evt.AmountMinor<=0 ||
            evt.Result is not (PaymentStatus.Succeeded or PaymentStatus.Failed)) throw Conflict();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(LockKey,ct);
        var existing=await db.Set<PaymentEventReceipt>().AsNoTracking().SingleOrDefaultAsync(
            e=>e.ProviderId==provider && e.EventId==evt.EventId,ct);
        var p=await db.Set<PaymentOperation>().SingleOrDefaultAsync(x=>x.Id==evt.OperationId && x.ProviderId==provider,ct);
        if(p is null || p.AmountMinor!=evt.AmountMinor) throw Conflict();
        if(existing is not null)
        {
            if(existing.OperationId!=p.Id || existing.BodyHash!=evt.BodyHash || existing.Result!=evt.Result ||
                p.Status!=evt.Result) throw Conflict();
            return Result(p);
        }
        if(p.Status!=PaymentStatus.Pending) throw Conflict();
        var now=clock.GetUtcNow();
        p.Confirm(evt.Result,now);
        db.Add(new PaymentEventReceipt(provider,evt.EventId,p.Id,evt.BodyHash,evt.Result,now));
        await tx.CommitAsync(ct); return Result(p);
    }

    private void RequireClean()
    {
        if(db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Payment service owns a clean transaction.");
        db.ChangeTracker.Clear();
    }
    private async Task<LoginSession> RequireSession(AuthenticatedActor actor,CancellationToken ct)
    {
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var account=accounts.SingleOrDefault(); var login=sessions.SingleOrDefault();
        if(account is null || account.Status!="active" || account.Role!=actor.Role || login is null) throw InvalidSession();
        CheckSession(login); return login;
    }
    private void CheckSession(LoginSession login)
    {
        var now=clock.GetUtcNow();
        if(login.RevokedAt is not null || login.UsedAt is not null || login.CreatedAt>now || login.AccessExpiresAt<=now)
            throw InvalidSession();
    }
    private static AppFault InvalidSession()=>new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
    private static AppFault Conflict()=>new(409,"state_conflict","الدليل المالي أو حالة العملية غير صالحة");
    private static Receipt Result(PaymentOperation p)=>new(p.Id,p.Kind,p.Status,p.AmountMinor,p.Version);
}
