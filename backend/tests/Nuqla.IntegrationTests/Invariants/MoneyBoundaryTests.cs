using System.Net;
using Microsoft.EntityFrameworkCore;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Wallets;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Invariants;

/// <summary>Limits, pages and periods of the money operations, through the API (#169).</summary>
public sealed class MoneyBoundaryTests
{
    private static Money Yer(long rials) => new(rials * 100, "YER");

    [PostgresFact]
    public Task QuotesAskedTogetherStopAtTheLimit() => A3World.Run(async w =>
    {
        await w.Fund(5000);
        var topUp = new TopUpQuoteRequest(Yer(100), await w.Provider());
        var transfer = new TransferQuoteRequest(w.Friend.Phone, Yer(100));
        foreach (var (path, body) in new (string, object)[] { ("wallet/top-up-quotes", topUp), ("wallet/transfer-quotes", transfer) })
        {
            var codes = await Task.WhenAll(Enumerable.Range(0, 26).Select(async _ =>
            {
                using var answer = await w.Send(w.Rider, HttpMethod.Post, path, body);
                return answer.StatusCode;
            }));
            Assert.Equal((20, 6), (codes.Count(c => c == HttpStatusCode.OK), codes.Count(c => c == HttpStatusCode.TooManyRequests)));
        }
        await using var db = w.Db();
        Assert.Equal(20, await db.Set<TopUp>().CountAsync(t => t.RiderId == w.Rider.Id && t.Status == TopUpStatus.Quoted));
        Assert.Equal(20, await db.Set<WalletTransfer>().CountAsync(t => t.SenderId == w.Rider.Id));
        await w.Balanced();
    });

    [PostgresFact]
    public Task NumbersCannotBeTriedOneAfterAnother() => A3World.Run(async w =>
    {
        Task<HttpResponseMessage> Ask(string phone, long rials) =>
            w.Send(w.Rider, HttpMethod.Post, "wallet/transfer-quotes", new TransferQuoteRequest(phone, Yer(rials)));
        // Without money the refusal still tells that the number has an account, so it counts too.
        for (var i = 0; i < 10; i++)
        {
            await w.Refused(HttpStatusCode.NotFound, "recipient_not_found", Ask(IdentityTestHost.Phone(), 100));
            await w.Refused(HttpStatusCode.Conflict, "insufficient_balance", Ask(w.Friend.Phone, 100));
        }
        await w.Refused(HttpStatusCode.TooManyRequests, "rate_limited", Ask(IdentityTestHost.Phone(), 100));
        await w.Refused(HttpStatusCode.TooManyRequests, "rate_limited", Ask(w.Friend.Phone, 100));
        // The limit is one rider's own, and an hour later it is over.
        await using var db = w.Db();
        Assert.Equal(20, await db.Set<MissedRecipient>().CountAsync(m => m.SenderId == w.Rider.Id));
        await db.Database.ExecuteSqlAsync($"""UPDATE wallet.missed_recipients SET "At" = "At" - interval '1 hour' WHERE "SenderId" = {w.Rider.Id}""");
        await w.Refused(HttpStatusCode.NotFound, "recipient_not_found", Ask(IdentityTestHost.Phone(), 100));
        Assert.Equal(1, await db.Set<MissedRecipient>().CountAsync(m => m.SenderId == w.Rider.Id));
    });

    [PostgresFact]
    public Task EveryProviderIsReachedPageByPage() => A3World.Run(async w =>
    {
        foreach (var actor in new[] { w.Rider, w.Captain })
        {
            var all = (await w.Get<RiderPaymentProviderPage>(actor, "payment-providers/available")).Items.Select(p => p.Id).ToArray();
            foreach (var size in new[] { 1, 2, all.Length })
            {
                var found = new List<Guid>();
                string? next = null;
                do
                {
                    var page = await w.Get<RiderPaymentProviderPage>(actor, $"payment-providers/available?limit={size}" + (next is null ? "" : "&cursor=" + next));
                    found.AddRange(page.Items.Select(p => p.Id));
                    next = page.NextCursor;
                } while (next is not null && found.Count <= all.Length);
                Assert.Equal(all, found);
            }
            using var unknown = await w.Send(actor, HttpMethod.Get, "payment-providers/available?cursor=" + Guid.NewGuid().ToString("N"));
            Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        }
    });

    [PostgresFact]
    public Task AnExpenseOnTheBorderOfTwoPeriodsBelongsToTheLaterOne() => A3World.Run(async w =>
    {
        var middle = w.Clock.Now.AddMinutes(-10);
        await w.Post<Expense>(w.Captain, "expenses", new ExpenseInput(Yer(10), "fuel", middle));
        async Task<long> Spent(DateTimeOffset from, DateTimeOffset to) => (await w.Get<ExpenseSummary>(w.Captain,
            $"expenses/summary?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}")).TotalExpenses.MinorUnits;
        Assert.Equal((0, 1000, 1000), (await Spent(middle.AddMinutes(-10), middle), await Spent(middle, middle.AddMinutes(10)),
            await Spent(middle.AddMinutes(-10), middle.AddMinutes(10))));
        // Without a period, what was just written down is in the month so far.
        await w.Post<Expense>(w.Captain, "expenses", new ExpenseInput(Yer(5), "fuel", w.Clock.Now));
        Assert.Equal(1500, (await w.Get<ExpenseSummary>(w.Captain, "expenses/summary")).TotalExpenses.MinorUnits);
    });

    /// <summary>A wallet holds at most what an amount can say; what does not fit is a plain answer and nothing moves (#202).</summary>
    [PostgresFact]
    public Task ATransferThatDoesNotFitTheOtherWalletIsAClearConflictAndChangesNothing() => A3World.Run(async w =>
    {
        await w.Fund(5000);
        await using (var fill = w.Db())
        {
            await using var tx = await new EfUnitOfWork(fill).BeginAsync(WalletLedgerService.LockKey, default);
            await new WalletBook(fill, w.Clock).PostAsync(WalletPostingKind.Funding, Guid.NewGuid(), w.Friend.Id, long.MaxValue - 50_000, default);
            await tx.CommitAsync(default);
        }
        var fits = await w.Post<TransferQuote>(w.Rider, "wallet/transfer-quotes", new TransferQuoteRequest(w.Friend.Phone, Yer(500)));
        var over = await w.Post<TransferQuote>(w.Rider, "wallet/transfer-quotes", new TransferQuoteRequest(w.Friend.Phone, Yer(100)));
        await w.Post<TransferReceipt>(w.Rider, "wallet/transfers", new TransferRequest(fits.Id));
        for (var i = 0; i < 2; i++)
            await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.Rider, HttpMethod.Post, "wallet/transfers", new TransferRequest(over.Id)));
        await using var db = w.Db();
        Assert.Equal((450_000, long.MaxValue), ((await new WalletBook(db, w.Clock).BalanceAsync(w.Rider.Id, default)).Available,
            (await new WalletBook(db, w.Clock).BalanceAsync(w.Friend.Id, default)).Available));
        Assert.Null((await db.Set<WalletTransfer>().SingleAsync(t => t.Id == over.Id)).CompletedAt);
        Assert.Equal(1, await db.Set<WalletPosting>().CountAsync(p => p.Kind == WalletPostingKind.Transfer));
    });
}
