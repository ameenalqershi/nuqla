using System.Diagnostics;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Support;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Wallets;
using Nuqla.IntegrationTests.Coverage;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.IntegrationTests.Payments;

/// <summary>A final erasure and money for the same person at the same moment: one of them comes first, the other
/// sees it, and a database that fails half way leaves neither half behind.</summary>
public sealed class ErasureRaceTests
{
    private static Money Yer(long rials) => new(rials * 100, "YER");

    /// <summary>Deleting a file takes as long as the test says: the erasure stays in the middle of its work.</summary>
    private sealed class SlowFiles : IPrivateAttachmentStorage
    {
        public readonly TaskCompletionSource Reached = new(TaskCreationOptions.RunContinuationsAsynchronously), Answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<UploadTicket> SignPutAsync(SupportAttachment attachment, CancellationToken ct) => throw new NotSupportedException();
        public Task<AttachmentAccess> SignReadAsync(Guid id, string objectVersion, DateTimeOffset expiresAt, CancellationToken ct) => throw new NotSupportedException();
        public Task<AttachmentVerificationEvidence> InspectAndScanAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteAsync(Guid id, string? objectVersion, CancellationToken ct) { Reached.TrySetResult(); return Answer.Task; }
    }

    private static async Task<PaymentIntent> PaidAndLeaving(A3World w, bool file = false)
    {
        await w.Fund(1000);
        var fare = await w.Pay(w.Trips[0], PaymentSettlement.WalletProvider);
        await w.Leave(w.Rider);
        if (!file) return fare;
        await using var db = w.Db();
        db.Add(new SupportAttachment(w.Rider.Id, "photo.png", "image/png", 100, new string('a', 64), w.Clock.Now));
        await db.SaveChangesAsync();
        return fare;
    }

    [PostgresFact]
    public Task ARefundAskedInTheMiddleOfAnErasureIsRefusedAtOnceAndHoldsUpNobodyElse() => A3World.Run(async w =>
    {
        var fare = await PaidAndLeaving(w, file: true);
        var files = new SlowFiles();
        var erasing = w.Erase(files);
        await files.Reached.Task.WaitAsync(TimeSpan.FromSeconds(20));
        var watch = Stopwatch.StartNew();
        await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.First, HttpMethod.Post, "refunds", new RefundRequest(fare.Id, Yer(100), "service", "wallet")));
        // Another rider's money moves while the files are still being deleted.
        var quote = await w.Post<TopUpQuote>(w.Friend, "wallet/top-up-quotes", new TopUpQuoteRequest(Yer(500), await Provider(w)));
        await w.Post<PaymentIntent>(w.Friend, "wallet/top-ups", new TopUpRequest(quote.Id));
        w.Clock.Now = w.Clock.Now.AddSeconds(4); await w.Work();
        Assert.Equal(500, await w.Balance(w.Friend));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), $"took {watch.Elapsed}");
        Assert.False(erasing.IsCompleted);
        files.Answer.SetResult();
        Assert.Equal(1, await erasing);
        await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.First, HttpMethod.Post, "refunds", new RefundRequest(fare.Id, Yer(100), "service", "wallet")));
        Assert.Equal(0, await w.Stored(w.Rider));
        await w.Balanced();
    });

    private static async Task<Guid> Provider(A3World w) => (await w.Get<RiderPaymentProviderPage>(w.Friend, "payment-providers/available")).Items[0].Id;

    [PostgresFact]
    public Task AnErasureWaitsForMoneyThatIsBeingWrittenAndThenKeepsTheAccount() => A3World.Run(async w =>
    {
        await PaidAndLeaving(w);
        Task<int> erasing;
        await using (var db = w.Db())
        {
            await using var tx = await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey, default);
            await new WalletBook(db, w.Clock).PostAsync(WalletPostingKind.Refund, Guid.NewGuid(), w.Rider.Id, 10_000, default);
            erasing = Task.Run(() => w.Erase());
            await Task.Delay(700);
            Assert.False(erasing.IsCompleted);
            await tx.CommitAsync(default);
        }
        Assert.Equal((0, 100, "pendingDeletion"), (await erasing, await w.Stored(w.Rider), await w.Status(w.Rider)));
        await using var read = w.Db();
        Assert.Equal(w.Rider.Phone, (await read.Set<UserAccount>().SingleAsync(a => a.Id == w.Rider.Id)).Phone);
    });

    [PostgresFact]
    public Task ErasuresAndCreditsRacingNeverLeaveMoneyInAnErasedAccount() => A3World.Run(async w =>
    {
        const int people = 24;
        var ids = new List<Guid>();
        await using (var db = w.Db())
        {
            for (var i = 0; i < people; i++)
            {
                var account = new UserAccount(Guid.NewGuid(), $"+96778{i:0000000}", "rider", w.Clock.Now.AddDays(-40));
                account.RequestDeletion(); ids.Add(account.Id);
                db.AddRange(account, new AccountDeletion(Guid.NewGuid(), account.Id, null, null, w.Clock.Now.AddDays(-31)));
            }
            await db.SaveChangesAsync();
        }
        async Task<bool> Credit(Guid id)
        {
            await using var db = w.Db();
            await using var tx = await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey, default);
            try { await new WalletBook(db, w.Clock).PostAsync(WalletPostingKind.Refund, Guid.NewGuid(), id, 10_000, default); }
            catch (AppFault fault) { Assert.Equal((409, "state_conflict"), (fault.Status, fault.Code)); return false; }
            await tx.CommitAsync(default);
            return true;
        }
        // From the other end, so the two meet somewhere in the middle; a second eraser joins, as on two servers.
        var erasing = Task.WhenAll(w.Erase(), w.Erase());
        var credited = new Dictionary<Guid, bool>();
        foreach (var batch in Enumerable.Reverse(ids).Chunk(3))
            foreach (var (id, done) in await Task.WhenAll(batch.Select(async id => (id, await Credit(id))))) credited[id] = done;
        await erasing;
        await using var read = w.Db();
        var erased = (await read.Set<AccountDeletion>().Where(d => d.ErasedAt != null).Select(d => d.ActorId).ToListAsync()).ToHashSet();
        foreach (var id in ids)
        {
            var (available, held) = await new WalletBook(read, w.Clock).BalanceAsync(id, default);
            Assert.Equal((credited[id] ? 10_000 : 0, 0), (available, held));
            Assert.False(credited[id] && erased.Contains(id), "money was left in an erased account");
        }
        // Whoever was neither credited nor erased met the erasure in the middle; the next pass takes them.
        await w.Erase();
        Assert.Equal(credited.Count(c => !c.Value), await read.Set<AccountDeletion>().CountAsync(d => d.ErasedAt != null));
        await w.Balanced();
    });

    [PostgresFact]
    public Task AnErasureThatFailsHalfWayErasesNothingAndIsDoneAgain() => A3World.Run(async w =>
    {
        await PaidAndLeaving(w, file: true);
        var files = new SlowFiles(); files.Answer.SetResult();
        await Sql(w, """
            CREATE FUNCTION identity.fail_now() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$;
            CREATE TRIGGER fail_now BEFORE UPDATE ON identity.account_deletions FOR EACH ROW EXECUTE FUNCTION identity.fail_now();
            """);
        Assert.Equal(0, await w.Erase(files));
        await using (var db = w.Db())
        {
            var account = await db.Set<UserAccount>().SingleAsync(a => a.Id == w.Rider.Id);
            Assert.Equal((w.Rider.Phone, w.Rider.FullName, "pendingDeletion"), (account.Phone, account.FullName, account.Status));
            Assert.Equal("photo.png", (await db.Set<SupportAttachment>().SingleAsync(f => f.OwnerId == w.Rider.Id)).FileName);
        }
        await Sql(w, "DROP TRIGGER fail_now ON identity.account_deletions");
        Assert.Equal(1, await w.Erase(files));
    });

    [PostgresFact]
    public Task AnApprovalThatFailsHalfWayLeavesTheRequestOpenAndThenPaysOnce() => A3World.Run(async w =>
    {
        var fare = await PaidAndLeaving(w);
        var refund = await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, Yer(100), "service", "wallet"));
        await Sql(w, """
            CREATE FUNCTION wallet.fail_now() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$;
            CREATE TRIGGER fail_now BEFORE INSERT ON wallet.postings FOR EACH ROW EXECUTE FUNCTION wallet.fail_now();
            """);
        var key = A3World.NewKey();
        Task<HttpResponseMessage> Approve() => w.Send(w.Second, HttpMethod.Post, $"refunds/{refund.Id}/decision", new Decision("approve"), refund.Version, key);
        using (var failed = await Approve()) Assert.True((int)failed.StatusCode >= 500, failed.StatusCode.ToString());
        await using (var db = w.Db())
        {
            Assert.Equal(RefundStatus.Pending, (await db.Set<Nuqla.Domain.Payments.RefundRequest>().SingleAsync()).Status);
            Assert.False(await db.Set<PaymentOperation>().AnyAsync(p => p.Kind == PaymentKind.Refund));
        }
        Assert.Equal((0, 0), (await w.Stored(w.Rider), await w.Erase()));
        await Sql(w, "DROP TRIGGER fail_now ON wallet.postings");
        Assert.Equal("succeeded", (await w.Ok<Refund>(Approve())).Status);
        Assert.Equal("succeeded", (await w.Ok<Refund>(Approve())).Status);
        Assert.Equal((100, 0), (await w.Stored(w.Rider), await w.Erase()));
        await w.Balanced();
    });

    private static async Task Sql(A3World w, string text) { await using var db = w.Db(); await db.Database.ExecuteSqlRawAsync(text); }
}
