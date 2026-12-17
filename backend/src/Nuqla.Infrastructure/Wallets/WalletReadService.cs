using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Wallets;

/// <summary>Read-only owner projection of the existing journal. Exactly one
/// YER wallet per account: its stable ID is the account ID. Version is one plus
/// the count of owned immutable postings. History shows the available-balance
/// leg; hold/release are internal movements, not incoming/outgoing external funds.</summary>
public sealed class WalletReadService(NuqlaDbContext db,TimeProvider clock,Nuqla.Application.Payments.IPaymentGateway? gateway=null)
{
    public async Task<Wallet> GetAsync(AuthenticatedActor actor,CancellationToken ct)
    {
        RequireActor(actor);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(WalletLedgerService.LockKey,ct);
        var (account,session)=await RequireSession(actor,ct);
        var rows=Owned(actor.Id);
        async Task<long> Bucket(WalletBucket bucket)
        {
            var credits=await rows.Where(x=>x.ToOwnerId==actor.Id && x.ToBucket==bucket).SumAsync(x=>(decimal)x.AmountMinor,ct);
            var debits=await rows.Where(x=>x.FromOwnerId==actor.Id && x.FromBucket==bucket).SumAsync(x=>(decimal)x.AmountMinor,ct);
            var total=credits-debits;
            if(total<0 || total>long.MaxValue)throw new InvalidOperationException("Wallet reconciliation failed.");
            return (long)total;
        }
        var available=await Bucket(WalletBucket.Available);
        var held=await Bucket(WalletBucket.Held);
        var count=await rows.LongCountAsync(ct);
        var latest=await rows.MaxAsync(x=>(DateTimeOffset?)x.OccurredAt,ct);
        CheckSession(session);
        return new(actor.Id,new(available,"YER"),new(held,"YER"),checked(count+1),
            latest is {} at && at>account.CreatedAt?at:account.CreatedAt,gateway?.Mode);
    }

    public async Task<LedgerEntryPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,CancellationToken ct)
    {
        RequireActor(actor);
        if(limit is <1 or >100)throw AppFault.Invalid("حجم الصفحة غير صحيح");
        Guid? after=null;
        if(cursor is not null)
        {
            if(!Guid.TryParseExact(cursor,"N",out var id)||id==Guid.Empty)throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            after=id;
        }
        await using var tx=await new EfUnitOfWork(db).BeginAsync(WalletLedgerService.LockKey,ct);
        var (_,session)=await RequireSession(actor,ct);
        // A payout leaves the held balance; the owner already saw that amount leave when it was held.
        var rows=Owned(actor.Id).Where(x=>x.Kind!=WalletPostingKind.Payout);
        if(after is {} anchorId)
        {
            // Cursor must itself be an owned journal row. Do not disclose
            // existence of another owner's posting or accept arbitrary offsets.
            var anchor=await rows.SingleOrDefaultAsync(x=>x.Id==anchorId,ct);
            if(anchor is null)throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            rows=rows.Where(x=>x.OccurredAt<anchor.OccurredAt ||
                (x.OccurredAt==anchor.OccurredAt && x.Id.CompareTo(anchorId)<0));
        }
        var page=await rows.OrderByDescending(x=>x.OccurredAt).ThenByDescending(x=>x.Id).Take(limit+1).ToListAsync(ct);
        CheckSession(session);
        return new(page.Take(limit).Select(x=>new LedgerEntry(x.Id,new(x.AmountMinor,"YER"),
            x.ToOwnerId==actor.Id && x.ToBucket==WalletBucket.Available?"credit":"debit",
            x.Kind.ToString().ToLowerInvariant(),x.ReferenceId,x.OccurredAt,Reference(x.ReferenceId),null)).ToArray(),
            page.Count>limit?page[limit-1].Id.ToString("N"):null);
    }

    public static string Reference(Guid id)=>"TX-"+id.ToString("N")[..8].ToUpperInvariant();
    private IQueryable<WalletPosting> Owned(Guid owner)=>db.Set<WalletPosting>().AsNoTracking()
        .Where(x=>x.FromOwnerId==owner || x.ToOwnerId==owner);
    private void RequireActor(AuthenticatedActor actor)
    {
        if(actor.Role is not ("rider" or "captain") || actor.Id==Guid.Empty || actor.SessionId==Guid.Empty)
            throw AppFault.Forbidden();
        if(db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Wallet read owns a clean transaction.");
    }
    private async Task<(UserAccount,LoginSession)> RequireSession(AuthenticatedActor actor,CancellationToken ct)
    {
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var account=accounts.SingleOrDefault();var session=sessions.SingleOrDefault();
        if(account is null||account.Role!=actor.Role||account.Status!="active"||session is null)throw InvalidSession();
        CheckSession(session);return(account,session);
    }
    private void CheckSession(LoginSession session)
    {
        var now=clock.GetUtcNow();
        if(session.RevokedAt is not null||session.UsedAt is not null||session.CreatedAt>now||session.AccessExpiresAt<=now)
            throw InvalidSession();
    }
    private static AppFault InvalidSession()=>new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
}
