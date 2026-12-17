using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Wallets;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Wallets;

/// <summary>Internal ledger with one global serialization fence for the initial
/// release. Every posting is balanced by construction; no mutable balance cache,
/// synthetic payment success or public endpoint. Server evidence is mandatory.</summary>
public sealed class WalletLedgerService(NuqlaDbContext db, TimeProvider clock, IWalletPostingAuthority authority)
{
    public const string LockKey = "wallet:ledger";
    public sealed record Balance(long Available, long Held);
    public sealed record Receipt(Guid Id, WalletPostingKind Kind, Guid ReferenceId,
        long AmountMinor, DateTimeOffset OccurredAt);

    public async Task<Balance> ReadAsync(AuthenticatedActor actor,CancellationToken ct)
    {
        RequireActor(actor); RequireClean();
        await using var tx = await new EfUnitOfWork(db).BeginAsync(LockKey,ct);
        var session = await RequireSession(actor,ct);
        var balance = await ReadBalance(actor.Id,ct);
        CheckSession(session,clock.GetUtcNow());
        return balance;
    }

    public async Task<Receipt> PostAsync(AuthenticatedActor actor,WalletPostingKind kind,
        Guid referenceId,CancellationToken ct)
    {
        RequireActor(actor); RequireClean();
        if (kind is not (WalletPostingKind.Funding or WalletPostingKind.Transfer or WalletPostingKind.Hold or WalletPostingKind.Release) || referenceId==Guid.Empty) throw AppFault.Invalid("مرجع العملية غير صالح");
        await using var tx = await new EfUnitOfWork(db).BeginAsync(LockKey,ct);
        var session = await RequireSession(actor,ct);
        var existing = await db.Set<WalletPosting>().AsNoTracking().SingleOrDefaultAsync(x=>
            x.Kind==kind && x.ReferenceId==referenceId,ct);
        if (existing is not null)
        {
            var owner = kind==WalletPostingKind.Funding ? existing.ToOwnerId : existing.FromOwnerId;
            if (owner!=actor.Id) throw AppFault.Missing();
            CheckSession(session,clock.GetUtcNow());
            return Result(existing);
        }
        var proof = await authority.ReadApprovedAsync(actor,kind,referenceId,ct);
        if (proof is null || proof.OwnerId!=actor.Id || proof.Kind!=kind || proof.ReferenceId!=referenceId ||
            proof.EvidenceId==Guid.Empty || proof.AmountMinor<=0 || proof.FeeMinor!=0 || proof.Currency!="YER")
            throw new AppFault(409,"state_conflict","الدليل المالي أو سياسة العملية غير معتمدة");
        if (await db.Set<WalletPosting>().AnyAsync(x=>x.EvidenceId==proof.EvidenceId,ct))
            throw new AppFault(409,"state_conflict","تم استخدام الدليل المالي سابقًا");
        if (kind==WalletPostingKind.Release)
        {
            var hold = await db.Set<WalletPosting>().AsNoTracking().SingleOrDefaultAsync(x=>
                x.Kind==WalletPostingKind.Hold && x.ReferenceId==referenceId,ct);
            if (hold is null || hold.FromOwnerId!=actor.Id || hold.AmountMinor!=proof.AmountMinor)
                throw new AppFault(409,"state_conflict","الحجز المالي غير مطابق");
        }
        WalletPosting posting;
        try { posting=WalletPosting.Create(kind,referenceId,proof.EvidenceId,actor.Id,
            proof.RecipientId,proof.AmountMinor,clock.GetUtcNow()); }
        catch (ArgumentException) { throw AppFault.Invalid("أطراف القيد غير صالحة"); }
        if (posting.ToOwnerId!=actor.Id)
        {
            var recipients=await db.Set<UserAccount>().FromSqlInterpolated($"""
                SELECT * FROM identity.accounts WHERE "Id"={posting.ToOwnerId} FOR SHARE
                """).AsNoTracking().ToListAsync(ct);
            if (recipients.SingleOrDefault() is not {Status:"active",Role:"rider" or "captain"})
                throw AppFault.Missing();
        }
        var source = await ReadBalance(actor.Id,ct);
        var debit = posting.FromBucket==WalletBucket.Available ? source.Available : source.Held;
        if (posting.FromOwnerId is not null && debit<posting.AmountMinor)
            throw new AppFault(409,"state_conflict","الرصيد غير كافٍ");
        var target = posting.ToOwnerId==actor.Id ? source : await ReadBalance(posting.ToOwnerId!.Value,ct);
        var credit = posting.ToBucket==WalletBucket.Available ? target.Available : target.Held;
        if (credit>long.MaxValue-posting.AmountMinor)
            throw new AppFault(409,"state_conflict","تجاوز حد الرصيد");
        CheckSession(session,clock.GetUtcNow());
        db.Add(posting);
        await tx.CommitAsync(ct);
        return Result(posting);
    }

    private async Task<Balance> ReadBalance(Guid owner,CancellationToken ct)
    {
        // Aggregate as numeric first, avoiding overflow from lifetime gross
        // turnover when the net balance itself is within the wire range.
        async Task<long> Bucket(WalletBucket bucket)
        {
            var credits=await db.Set<WalletPosting>().Where(x=>x.ToOwnerId==owner && x.ToBucket==bucket)
                .SumAsync(x=>(decimal)x.AmountMinor,ct);
            var debits=await db.Set<WalletPosting>().Where(x=>x.FromOwnerId==owner && x.FromBucket==bucket)
                .SumAsync(x=>(decimal)x.AmountMinor,ct);
            var total=credits-debits;
            if (total<0 || total>long.MaxValue)
                throw new InvalidOperationException("Ledger reconciliation failed.");
            return (long)total;
        }
        return new(await Bucket(WalletBucket.Available),await Bucket(WalletBucket.Held));
    }

    private void RequireClean()
    {
        if (db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Ledger owns a clean transaction.");
        db.ChangeTracker.Clear();
    }
    private static void RequireActor(AuthenticatedActor actor)
    {
        if (actor.Role is not ("rider" or "captain") || actor.Id==Guid.Empty || actor.SessionId==Guid.Empty)
            throw AppFault.Forbidden();
    }
    private async Task<LoginSession> RequireSession(AuthenticatedActor actor,CancellationToken ct)
    {
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var account=accounts.SingleOrDefault();
        var session=sessions.SingleOrDefault();
        if (account is null || account.Status!="active" || account.Role!=actor.Role || session is null)
            throw InvalidSession();
        CheckSession(session,clock.GetUtcNow());
        return session;
    }
    private static void CheckSession(LoginSession session,DateTimeOffset now)
    {
        if (session.RevokedAt is not null || session.UsedAt is not null ||
            session.CreatedAt>now || session.AccessExpiresAt<=now) throw InvalidSession();
    }
    private static AppFault InvalidSession() =>
        new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
    private static Receipt Result(WalletPosting p)=>new(p.Id,p.Kind,p.ReferenceId,p.AmountMinor,p.OccurredAt);
}
