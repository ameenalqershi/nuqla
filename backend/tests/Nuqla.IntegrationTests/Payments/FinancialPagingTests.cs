using System.Net;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Payments;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Payments;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Wallets;
using Nuqla.IntegrationTests.Coverage;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.IntegrationTests.Payments;

/// <summary>Pages of money lists: every row is reachable, none is skipped when work is decided between two
/// pages, and a page starts only from a row that this server showed to this person.</summary>
public sealed class FinancialPagingTests
{
    private static Money Yer(long rials) => new(rials * 100, "YER");
    private static string Next(string? cursor) => cursor is null ? "" : "&cursor=" + cursor;
    // The same row an hour later: the time is the first sixteen digits.
    private static string Later(string cursor) => (Convert.ToInt64(cursor[..16], 16) + TimeSpan.TicksPerHour).ToString("x16") + cursor[16..];
    private static string Unknown(string cursor) => cursor[..16] + Guid.NewGuid().ToString("N") + cursor[48..];
    private static Task Rejected(A3World w, Nuqla.Domain.Identity.UserAccount who, string path, string cursor) =>
        w.Refused(HttpStatusCode.BadRequest, "validation_failed", w.Send(who, HttpMethod.Get, path + "?limit=1&cursor=" + cursor));

    [PostgresFact]
    public Task CaptainReadsEveryWithdrawalAccountPageByPage() => A3World.Run(async w =>
    {
        var provider = await w.Provider(); var saved = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            // Two accounts share one moment.
            if (i != 2) w.Clock.Now = w.Clock.Now.AddSeconds(1);
            saved.Add((await w.Post<PayoutMethod>(w.Captain, "payout-methods", new PayoutMethodInput(provider, "+96777123456" + i))).Id);
        }
        foreach (var limit in new[] { 1, 3, 4 })
        {
            var read = new List<Guid>(); string? cursor = null;
            do
            {
                var page = await w.Get<PayoutMethodPage>(w.Captain, $"payout-methods?limit={limit}{Next(cursor)}");
                Assert.InRange(page.Items.Count, 1, limit);
                read.AddRange(page.Items.Select(x => x.Id)); cursor = page.NextCursor;
            } while (cursor is not null);
            Assert.Equal(saved.Order(), read.Order());
        }
        var first = (await w.Get<PayoutMethodPage>(w.Captain, "payout-methods?limit=1")).NextCursor!;
        await Rejected(w, w.Captain, "payout-methods", Later(first));
        await Rejected(w, w.Captain, "payout-methods", Unknown(first));
    });

    [PostgresFact]
    public Task DecidingTheLastRowShownNeverHidesTheWorkBehindIt() => A3World.Run(async w =>
    {
        for (var i = 0; i < 3; i++) await FundAgain(w, 1000 * (i + 1));
        var fare = await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, Yer(1000)));
        var refunds = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            w.Clock.Now = w.Clock.Now.AddSeconds(1);
            refunds.Add((await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, Yer(100), "wrong_amount", "original"))).Id);
        }
        var page = await w.Get<RefundPage>(w.Second, "refunds?limit=1");
        Assert.Equal(refunds[2], Assert.Single(page.Items).Id);
        await Rejected(w, w.Second, "refunds", Later(page.NextCursor!));
        await Rejected(w, w.Second, "refunds", Unknown(page.NextCursor!));
        // The row still waits, so it was never shown among the decided ones.
        await Rejected(w, w.Second, "refunds", page.NextCursor![..48] + "1");
        await w.Post<Refund>(w.Third, $"refunds/{refunds[2]}/decision", new Decision("approve"), 1);
        var rest = await w.Get<RefundPage>(w.Second, "refunds?limit=10" + Next(page.NextCursor));
        Assert.Equal([refunds[1], refunds[0]], rest.Items.Select(r => r.Id));

        var records = await w.Get<ReconciliationPage>(w.First, "reconciliations?limit=1");
        var shown = Assert.Single(records.Items); var cursor = records.NextCursor!;
        var behind = (await w.Get<ReconciliationPage>(w.First, "reconciliations?limit=100" + Next(cursor))).Items.Select(r => r.Id).ToArray();
        Assert.Equal(2, behind.Length);
        await Rejected(w, w.First, "reconciliations", Later(cursor));
        await Rejected(w, w.First, "reconciliations", Unknown(cursor));
        foreach (var group in new[] { "0", "2", "7" }) await Rejected(w, w.First, "reconciliations", cursor[..48] + group);
        await w.Post<Reconciliation>(w.Second, $"reconciliations/{shown.Id}/decision", new Decision("approve"), shown.Version);
        Assert.Equal(behind, (await w.Get<ReconciliationPage>(w.First, "reconciliations?limit=100" + Next(cursor))).Items.Select(r => r.Id));

        var paid = (await w.Get<PaymentIntentPage>(w.Rider, "payments?limit=1")).NextCursor!;
        await Rejected(w, w.Rider, "payments", Later(paid)); await Rejected(w, w.Rider, "payments", Unknown(paid));
        await w.Balanced();
    });

    [PostgresFact]
    public Task AReconciliationCursorOfAnotherCityIsRefused() => A4World.Run(async w =>
    {
        var first = await w.Get<ReconciliationPage>(w.Owner, "reconciliations?limit=1");
        var near = w.Cities[0].TopUp == Assert.Single(first.Items).Id;
        var (own, foreign) = near ? (w.Near1, w.Far1) : (w.Far1, w.Near1);
        Assert.Equal(200, (await w.Status(own, HttpMethod.Get, "reconciliations?limit=1" + Next(first.NextCursor))).Item1);
        Assert.Equal(400, (await w.Status(foreign, HttpMethod.Get, "reconciliations?limit=1" + Next(first.NextCursor))).Item1);
    });

    /// <summary>A code the database cannot hold must not leave the money waiting for ever.</summary>
    [PostgresFact]
    public Task AnUnusableProviderFailureCodeStillEndsThePayment() => A3World.Run(async w =>
    {
        foreach (var code in new[] { "provider\0error", new string('x', 61), " ", "no_balance" })
        {
            var quote = await w.Post<TopUpQuote>(w.Rider, "wallet/top-up-quotes", new TopUpQuoteRequest(Yer(1000), await w.Provider()));
            var top = await w.Post<PaymentIntent>(w.Rider, "wallet/top-ups", new TopUpRequest(quote.Id));
            await using (var db = w.Db())
                await new PaymentSettlement(db, new EfUnitOfWork(db), new Refusing(code), new WalletBook(db, w.Clock), w.Clock).AdvanceAsync(top.Id, default);
            await using var check = w.Db();
            var stored = await check.Set<TopUp>().SingleAsync(t => t.Id == top.Id);
            Assert.Equal((TopUpStatus.Failed, code == "no_balance" ? code : "declined"), (stored.Status, stored.FailureCode));
        }
        Assert.Equal(0, await w.Balance(w.Rider));
    });

    private static async Task FundAgain(A3World w, long rials)
    {
        var quote = await w.Post<TopUpQuote>(w.Rider, "wallet/top-up-quotes", new TopUpQuoteRequest(Yer(rials), await w.Provider()));
        var top = await w.Post<PaymentIntent>(w.Rider, "wallet/top-ups", new TopUpRequest(quote.Id));
        w.Clock.Now = w.Clock.Now.AddSeconds(4);
        Assert.Equal("succeeded", (await w.Get<PaymentIntent>(w.Rider, $"payments/{top.Id}")).Status);
    }

    private sealed class Refusing(string code) : IPaymentGateway
    {
        public string Mode => "sandbox";
        public IReadOnlyList<GatewayProvider> Providers => [];
        public Task<GatewayResult> ProcessAsync(GatewayOrder order, CancellationToken ct) => Task.FromResult(new GatewayResult(PaymentStatus.Failed, "", 0, code));
    }
}
