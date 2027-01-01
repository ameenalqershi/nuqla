using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Wallets;

/// <summary>Writes postings inside the caller's transaction. A balance is always the sum of the journal,
/// and the database itself refuses an overdraft, a balance it cannot hold or a changed posting.</summary>
public sealed class WalletBook(NuqlaDbContext db, TimeProvider clock)
{
    public async Task LockAsync(CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("A posting requires the caller's transaction.");
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({WalletLedgerService.LockKey}, 0))", ct);
    }

    public async Task<(long Available, long Held)> BalanceAsync(Guid owner, CancellationToken ct)
    {
        async Task<long> Bucket(WalletBucket bucket) => (long)(
            await db.Set<WalletPosting>().Where(x => x.ToOwnerId == owner && x.ToBucket == bucket).SumAsync(x => (decimal)x.AmountMinor, ct) -
            await db.Set<WalletPosting>().Where(x => x.FromOwnerId == owner && x.FromBucket == bucket).SumAsync(x => (decimal)x.AmountMinor, ct));
        return (await Bucket(WalletBucket.Available), await Bucket(WalletBucket.Held));
    }

    /// <summary>Whether somebody can still come for this wallet's money. A person who asked for deletion signs in to
    /// withdraw it, and their final erasure waits while they are owed anything; an erased account is nobody's. The row
    /// stays shared until the caller's transaction ends, so the erasure sees what is being promised here.</summary>
    public async Task<bool> HasOwnerAsync(Guid owner, CancellationToken ct)
    {
        // Only a request that is already waiting leads to an erasure, so nobody else's row needs the lock.
        if ((await db.Database.SqlQuery<string>($"""SELECT "Status" AS "Value" FROM identity.accounts WHERE "Id" = {owner}""").ToListAsync(ct)).SingleOrDefault() != "pendingDeletion") return true;
        // The erasure holds the row while it deletes files over the network: every payment would wait for it here.
        var phone = (await db.Database.SqlQuery<string>($"""SELECT "Phone" AS "Value" FROM identity.accounts WHERE "Id" = {owner} FOR SHARE SKIP LOCKED""").ToListAsync(ct)).SingleOrDefault()
            ?? throw new AppFault(409, "state_conflict", "حساب المستلم يتغير الآن. أعد المحاولة بعد قليل");
        return !phone.StartsWith(UserAccount.ErasedPhone, StringComparison.Ordinal);
    }

    /// <summary>Saved at once, so the next posting of this transaction sees the new balance.</summary>
    public async Task PostAsync(WalletPostingKind kind, Guid reference, Guid owner, long amount, CancellationToken ct, Guid? recipient = null)
    {
        await LockAsync(ct);
        if (kind is WalletPostingKind.Transfer or WalletPostingKind.Hold or WalletPostingKind.Payment && (await BalanceAsync(owner, ct)).Available < amount)
            throw new AppFault(409, "insufficient_balance", "رصيد محفظتك لا يكفي لهذه العملية");
        var posting = WalletPosting.Create(kind, reference, Guid.NewGuid(), owner, recipient, amount, clock.GetUtcNow());
        if (posting.ToOwnerId is { } receiver)
        {
            if (!await HasOwnerAsync(receiver, ct)) throw new AppFault(409, "state_conflict", "حُذف الحساب المستلم نهائيًا، فلا محفظة له تستقبل المبلغ");
            var (available, held) = await BalanceAsync(receiver, ct);
            // The sender learns only that the amount does not fit, never the other wallet's balance.
            if ((posting.ToBucket == WalletBucket.Held ? held : available) > long.MaxValue - amount)
                throw new AppFault(409, "state_conflict", "لا تتسع المحفظة المستلمة لهذا المبلغ. جرّب مبلغًا أقل أو تواصل مع الدعم");
        }
        db.Add(posting);
        await db.SaveChangesAsync(ct);
    }
}
