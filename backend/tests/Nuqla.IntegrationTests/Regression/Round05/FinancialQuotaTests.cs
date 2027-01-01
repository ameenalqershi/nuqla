using System.Net;
using Microsoft.EntityFrameworkCore;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Regression.Round05;

public sealed class FinancialQuotaTests
{
    private static Money Yer(long rials) => new(rials * 100, "YER");

    [PostgresFact]
    public Task ConcurrentTopUpQuotesCannotExceedTwentyOpenQuotes() => A3World.Run(async w =>
    {
        var provider = await w.Provider();
        var input = new TopUpQuoteRequest(Yer(100), provider);
        for (var i = 0; i < 19; i++)
            await w.Post<TopUpQuote>(w.Rider, "wallet/top-up-quotes", input);
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            w.Send(w.Rider, HttpMethod.Post, "wallet/top-up-quotes", input)));
        try
        {
            await using var db = w.Db();
            var count = await db.Set<TopUp>().CountAsync(t => t.RiderId == w.Rider.Id && t.Status == TopUpStatus.Quoted);
            Assert.Equal(20, count);
            Assert.Single(responses, r => r.IsSuccessStatusCode);
            Assert.All(responses.Where(r => !r.IsSuccessStatusCode), r => Assert.Equal(HttpStatusCode.TooManyRequests, r.StatusCode));
        }
        finally { foreach (var response in responses) response.Dispose(); }
        Assert.Equal(0, await w.Balance(w.Rider));
        await w.Balanced();
    });

    [PostgresFact]
    public Task ConcurrentTransferQuotesCannotExceedTwentyOpenQuotes() => A3World.Run(async w =>
    {
        await w.Fund(5000);
        var input = new TransferQuoteRequest(w.Friend.Phone, Yer(100));
        for (var i = 0; i < 19; i++)
            await w.Post<TransferQuote>(w.Rider, "wallet/transfer-quotes", input);
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            w.Send(w.Rider, HttpMethod.Post, "wallet/transfer-quotes", input)));
        try
        {
            await using var db = w.Db();
            var count = await db.Set<WalletTransfer>().CountAsync(t => t.SenderId == w.Rider.Id && t.CompletedAt == null);
            Assert.Equal(20, count);
            Assert.Single(responses, r => r.IsSuccessStatusCode);
            Assert.All(responses.Where(r => !r.IsSuccessStatusCode), r => Assert.Equal(HttpStatusCode.TooManyRequests, r.StatusCode));
        }
        finally { foreach (var response in responses) response.Dispose(); }
        Assert.Equal(5000, await w.Balance(w.Rider));
        Assert.Equal(0, await w.Balance(w.Friend));
        await w.Balanced();
    });

    [PostgresFact]
    public Task FailedRecipientLookupsAreSubjectToDocumentedLookupBudget() => A3World.Run(async w =>
    {
        // Only one synthetic number in a disposable fixture DB, never a real person's account.
        var absent = IdentityTestHost.Phone();
        await using (var db = w.Db())
            Assert.False(await db.Set<UserAccount>().AnyAsync(a => a.Phone == absent));
        var input = new TransferQuoteRequest(absent, Yer(100));
        for (var i = 0; i < 20; i++)
            await w.Refused(HttpStatusCode.NotFound, "recipient_not_found",
                w.Send(w.Rider, HttpMethod.Post, "wallet/transfer-quotes", input));
        await w.Refused(HttpStatusCode.TooManyRequests, "rate_limited",
            w.Send(w.Rider, HttpMethod.Post, "wallet/transfer-quotes", input));
        await w.Balanced();
    });
}
