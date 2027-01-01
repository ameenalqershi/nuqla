using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Profiles;
using Nuqla.Infrastructure.Wallets;
using Nuqla.IntegrationTests.Coverage;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.IntegrationTests.Payments;

/// <summary>Money owed to somebody who asked for their account to be deleted. The owner's policy: it goes to their
/// wallet, and nothing of theirs is erased until they come back and take it. An erased account gets no money at all.</summary>
public sealed class DeletedAccountMoneyTests
{
    private static Money Yer(long rials) => new(rials * 100, "YER");

    [PostgresFact]
    public Task RefundToSomeoneLeavingWaitsInTheirWalletUntilTheyReturnAndSpendIt() => A3World.Run(async w =>
    {
        await w.Fund(1000);
        var fare = await w.Pay(w.Trips[0], PaymentSettlement.WalletProvider);
        await w.Leave(w.Rider);
        var refund = await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, Yer(300), "service", "wallet"));
        // Nobody decided yet, and the wallet is still empty: the promise alone keeps the account.
        Assert.Equal((0, "pendingDeletion"), (await w.Erase(), await w.Status(w.Rider)));
        Assert.Equal("succeeded", (await w.Post<Refund>(w.Second, $"refunds/{refund.Id}/decision", new Decision("approve"), refund.Version)).Status);
        Assert.Equal((0, 0), (await w.Erase(), await w.Erase()));
        Assert.Equal((300, "pendingDeletion"), (await w.Stored(w.Rider), await w.Status(w.Rider)));
        await using (var db = w.Db())
        {
            Assert.Null((await db.Set<AccountDeletion>().SingleAsync(d => d.ActorId == w.Rider.Id)).ErasedAt);
            // Staff read once that somebody must be called, without an amount.
            var entry = Assert.Single(await db.Set<AuditEntry>().Where(e => e.Action == "rider.deletion_wait").ToListAsync());
            Assert.Equal((AuditEntry.Console, "rider", w.Rider.Id), (entry.ActorId, entry.ResourceType, entry.ResourceId));
            Assert.DoesNotContain("300", entry.After!);
            // The person reads on their return why there is money; no device is left to push to.
            var notice = Assert.Single(await db.Set<RecipientNotice>().Where(n => n.RecipientId == w.Rider.Id && n.Title == "اكتمل الاسترداد").ToListAsync());
            Assert.False(await db.Set<Nuqla.Infrastructure.Persistence.OutboxMessage>().AnyAsync(m => m.Id == notice.Id));
        }

        await w.Return(w.Rider);
        var quote = await w.Post<TransferQuote>(w.Rider, "wallet/transfer-quotes", new TransferQuoteRequest(w.Friend.Phone, Yer(300)));
        await w.Post<TransferReceipt>(w.Rider, "wallet/transfers", new TransferRequest(quote.Id));
        await w.Leave(w.Rider);
        Assert.Equal(1, await w.Erase());
        Assert.Equal((0, 300), (await w.Stored(w.Rider), await w.Balance(w.Friend)));
        await w.Balanced();
    });

    [PostgresFact]
    public Task RefundToTheOutsideWalletKeepsTheAccountOnlyUntilTheProviderAnswers() => A3World.Run(async w =>
    {
        var fare = await w.Pay(w.Trips[0], await w.Provider());
        await w.Leave(w.Rider);
        var refund = await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, Yer(200), "service", "original"));
        Assert.Equal(0, await w.Erase());
        await w.Post<Refund>(w.Second, $"refunds/{refund.Id}/decision", new Decision("approve"), refund.Version);
        Assert.Equal((0, "pendingDeletion"), (await w.Erase(), await w.Status(w.Rider)));
        w.Clock.Now = w.Clock.Now.AddSeconds(4); await w.Work();
        Assert.Equal(1, await w.Erase());
        await using var db = w.Db();
        Assert.Equal(RefundStatus.Succeeded, (await db.Set<Nuqla.Domain.Payments.RefundRequest>().SingleAsync()).Status);
        Assert.Equal((0, 0), (await w.Stored(w.Rider), await db.Set<RecipientNotice>().CountAsync(n => n.RecipientId == w.Rider.Id)));
        await w.Balanced();
    });

    [PostgresFact]
    public Task ARefusedRefundNoLongerKeepsTheAccount() => A3World.Run(async w =>
    {
        await w.Fund(1000);
        var fare = await w.Pay(w.Trips[0], PaymentSettlement.WalletProvider);
        await w.Leave(w.Rider);
        var refund = await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, Yer(200), "service", "wallet"));
        Assert.Equal(0, await w.Erase());
        await w.Post<Refund>(w.Second, $"refunds/{refund.Id}/decision", new Decision("reject", "not_justified"), refund.Version);
        Assert.Equal((1, 0), (await w.Erase(), await w.Stored(w.Rider)));
    });

    [PostgresFact]
    public Task AnErasedRiderGetsMoneyOnlyWhereItCameFromOutside() => A3World.Run(async w =>
    {
        await w.Fund(1000);
        var inside = await w.Pay(w.Trips[0], PaymentSettlement.WalletProvider);
        var outside = await w.Pay(w.Trips[1], await w.Provider());
        await w.Leave(w.Rider);
        Assert.Equal(1, await w.Erase());

        foreach (var (payment, method, word) in new[] { (inside, "original", "نهائيًا"), (inside, "wallet", "نهائيًا"), (outside, "wallet", "وسيلة الدفع الأصلية") })
        {
            using var answer = await w.Send(w.First, HttpMethod.Post, "refunds", new RefundRequest(payment.Id, Yer(100), "service", method));
            var text = System.Text.RegularExpressions.Regex.Unescape(await answer.Content.ReadAsStringAsync());
            Assert.True(answer.StatusCode == HttpStatusCode.Conflict && text.Contains("state_conflict") && text.Contains(word), text);
        }
        await using (var db = w.Db())
        {
            Assert.Equal(0, await db.Set<Nuqla.Domain.Payments.RefundRequest>().CountAsync());
            Assert.Equal(0, await db.Set<AuditEntry>().CountAsync(e => e.Action.StartsWith("refund.")));
        }

        var refund = await w.Post<Refund>(w.First, "refunds", new RefundRequest(outside.Id, Yer(100), "service", "original"));
        await w.Post<Refund>(w.Second, $"refunds/{refund.Id}/decision", new Decision("approve"), refund.Version);
        w.Clock.Now = w.Clock.Now.AddSeconds(4); await w.Work();
        await using (var db = w.Db())
        {
            Assert.Equal(RefundStatus.Succeeded, (await db.Set<Nuqla.Domain.Payments.RefundRequest>().SingleAsync()).Status);
            Assert.Equal(0, await db.Set<RecipientNotice>().CountAsync(n => n.RecipientId == w.Rider.Id));
        }
        Assert.Equal(0, await w.Stored(w.Rider));
        await w.Balanced();
    });

    [PostgresFact]
    public Task ARefundAskedBeforeTheErasureExistedIsRefusedWholeWhenApproved() => A3World.Run(async w =>
    {
        // A server that ran before this rule could erase an account with a request still open.
        await w.Fund(1000);
        var fare = await w.Pay(w.Trips[0], PaymentSettlement.WalletProvider);
        var refund = await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, Yer(100), "service", "wallet"));
        await using (var db = w.Db())
        {
            var account = await db.Set<UserAccount>().SingleAsync(a => a.Id == w.Rider.Id);
            account.RequestDeletion(); account.Erase(); await db.SaveChangesAsync();
        }
        await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.Second, HttpMethod.Post, $"refunds/{refund.Id}/decision", new Decision("approve"), refund.Version));
        await using (var db = w.Db())
        {
            Assert.Equal(RefundStatus.Pending, (await db.Set<Nuqla.Domain.Payments.RefundRequest>().SingleAsync()).Status);
            Assert.False(await db.Set<PaymentOperation>().AnyAsync(p => p.Kind == PaymentKind.Refund));
        }
        Assert.Equal("rejected", (await w.Post<Refund>(w.Second, $"refunds/{refund.Id}/decision", new Decision("reject", "needs_review"), refund.Version)).Status);
        Assert.Equal(0, await w.Stored(w.Rider));
        await w.Balanced();
    });

    [PostgresFact]
    public Task ATipKeepsALeavingCaptainAndNeverEntersAnErasedOne() => A3World.Run(async w =>
    {
        await w.Fund(5000);
        foreach (var trip in w.Trips) await w.Pay(trip, PaymentSettlement.WalletProvider);
        var account = await w.Post<PayoutMethod>(w.Captain, "payout-methods", new PayoutMethodInput(await w.Provider(), "+967771234567"));
        async Task Withdraw(long rials)
        {
            var asked = await w.Post<Withdrawal>(w.Captain, "withdrawals", new WithdrawalRequest(Yer(rials), account.Id));
            await w.Post<Withdrawal>(w.First, $"withdrawals/{asked.Id}/decision", new Decision("approve"), asked.Version);
            w.Clock.Now = w.Clock.Now.AddSeconds(4); await w.Work();
        }
        await Withdraw(2700);
        await w.Leave(w.Captain);
        await w.Post<PaymentIntent>(w.Rider, "tips", new TipRequest(w.Trips[0], Yer(500)));
        Assert.Equal((0, 500), (await w.Erase(), await w.Stored(w.Captain)));
        await using (var db = w.Db()) Assert.Equal(1, await db.Set<AuditEntry>().CountAsync(e => e.Action == "captain.deletion_wait" && e.ResourceId == w.Captain.Id));

        await w.Return(w.Captain);
        await Withdraw(500);
        await w.Leave(w.Captain);
        Assert.Equal(1, await w.Erase());
        var before = await w.Balance(w.Rider);
        await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.Rider, HttpMethod.Post, "tips", new TipRequest(w.Trips[1], Yer(100))));
        // Refused whole: the rider keeps the money and no tip is recorded.
        Assert.Equal((before, 0), (await w.Balance(w.Rider), await w.Stored(w.Captain)));
        await using (var db = w.Db()) Assert.Equal(1, await db.Set<PaymentOperation>().CountAsync(p => p.Kind == PaymentKind.Tip));
        await w.Balanced();
    });
}

/// <summary>People of the money world leaving, coming back and being erased.</summary>
internal static class LeavingPeople
{
    public static async Task<PaymentIntent> Pay(this A3World w, Guid trip, Guid method)
    {
        var fare = await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(trip, method, new(100_000, "YER")));
        if (method == PaymentSettlement.WalletProvider) return fare;
        w.Clock.Now = w.Clock.Now.AddSeconds(4);
        fare = await w.Get<PaymentIntent>(w.Rider, $"payments/{fare.Id}");
        Assert.Equal("succeeded", fare.Status);
        return fare;
    }

    /// <summary>The request was made long enough ago for the waiting time to be over.</summary>
    public static async Task Leave(this A3World w, UserAccount who)
    {
        await using var db = w.Db();
        (await db.Set<UserAccount>().SingleAsync(a => a.Id == who.Id)).RequestDeletion();
        db.Add(new AccountDeletion(Guid.NewGuid(), who.Id, null, null, w.Clock.Now.AddDays(-31)));
        await db.SaveChangesAsync();
    }

    public static async Task Return(this A3World w, UserAccount who)
    {
        await using var scope = w.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var account = await db.Set<UserAccount>().SingleAsync(a => a.Id == who.Id);
        await new IdentityRepository(db).EndDueSuspensionAsync(account, w.Clock.Now, default);
        Assert.Equal("active", account.Status);
        w.Tokens[who.Id] = scope.ServiceProvider.GetRequiredService<SessionService>().Create(account).AccessToken;
        await db.SaveChangesAsync();
    }

    public static async Task<int> Erase(this A3World w, IPrivateAttachmentStorage? files = null)
    {
        await using var db = w.Db();
        return await new AccountPrivacyService(db, null!, new EfUnitOfWork(db), null!, null!, w.Clock, storage: files).EraseDueAsync(default);
    }

    public static async Task<string> Status(this A3World w, UserAccount who)
    { await using var db = w.Db(); return await db.Set<UserAccount>().Where(a => a.Id == who.Id).Select(a => a.Status).SingleAsync(); }

    /// <summary>What the journal holds for somebody who cannot sign in to read it.</summary>
    public static async Task<long> Stored(this A3World w, UserAccount who)
    { await using var db = w.Db(); var (available, held) = await new WalletBook(db, w.Clock).BalanceAsync(who.Id, default); return (available + held) / 100; }
}
