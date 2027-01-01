using System.Net;
using Microsoft.EntityFrameworkCore;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Payments;
using Nuqla.Infrastructure.Payments;
using Nuqla.IntegrationTests.Coverage;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.IntegrationTests.Regression.Round10;

public sealed class FinancialQueueTests
{
    private static string Cursor(DateTimeOffset at, Guid id) => at.UtcTicks.ToString("x16") + id.ToString("N");
    private static Money Yer(long rials) => new(rials * 100, "YER");

    private static async Task<Guid[]> Accounts(A3World w, int count)
    {
        var provider = await w.Provider();
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            w.Clock.Now = w.Clock.Now.AddSeconds(1);
            ids.Add((await w.Post<PayoutMethod>(w.Captain, "payout-methods", new PayoutMethodInput(provider, "+96777123456" + i))).Id);
        }
        return ids.ToArray();
    }

    private static Task TraverseAccounts(int count, int limit) => A3World.Run(async w =>
    {
        var expected = await Accounts(w, count);
        var found = new List<Guid>();
        string? cursor = null;
        for (var i = 0; i <= count; i++)
        {
            var page = await w.Get<PayoutMethodPage>(w.Captain, "payout-methods?limit=" + limit +
                (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
            Assert.InRange(page.Items.Count, 0, limit);
            found.AddRange(page.Items.Select(x => x.Id));
            cursor = page.NextCursor;
            if (cursor is null) break;
        }
        Assert.Null(cursor);
        Assert.Equal(expected.Order(), found.Order());
        Assert.Equal(found.Count, found.Distinct().Count());
        await w.Balanced();
    });

    [PostgresFact] public Task OneRowPagesCannotHideOtherPayoutAccounts() => TraverseAccounts(3, 1);
    [PostgresFact] public Task PartialFinalPageReturnsAllFivePayoutAccounts() => TraverseAccounts(5, 2);
    [PostgresFact] public Task ExactFullPageReturnsAllPayoutAccounts() => TraverseAccounts(3, 3);

    private static async Task<Refund[]> Refunds(A3World w)
    {
        await w.Fund(5000);
        var fare = await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, Yer(1000)));
        var refunds = new List<Refund>();
        for (var i = 0; i < 3; i++)
        {
            w.Clock.Now = w.Clock.Now.AddSeconds(1);
            refunds.Add(await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, Yer(100), "wrong_amount", "original")));
        }
        return refunds.ToArray();
    }

    [PostgresFact]
    public Task DecidingTheFirstRefundMustNotHideStillPendingRefundsOnNextPage() => A3World.Run(async w =>
    {
        var refunds = await Refunds(w);
        var first = await w.Get<RefundPage>(w.Second, "refunds?limit=1");
        Assert.Equal(refunds[2].Id, Assert.Single(first.Items).Id);
        Assert.NotNull(first.NextCursor);
        await w.Post<Refund>(w.Third, $"refunds/{refunds[2].Id}/decision", new Decision("approve"), 1);
        using var response = await w.Send(w.Second, HttpMethod.Get, "refunds?limit=10&cursor=" + Uri.EscapeDataString(first.NextCursor!));
        // Invalidating a changed cursor explicitly is safe; a successful page
        // silently omitting both still-pending rows is not.
        if (response.StatusCode != HttpStatusCode.BadRequest)
        {
            var page = await w.Decode<RefundPage>(response);
            Assert.Contains(page.Items, r => r.Id == refunds[0].Id);
            Assert.Contains(page.Items, r => r.Id == refunds[1].Id);
        }
        await using var db = w.Db();
        Assert.Equal(2, await db.Set<Nuqla.Domain.Payments.RefundRequest>().CountAsync(x => x.Status == RefundStatus.Pending));
        await w.Balanced();
    });

    [PostgresFact]
    public Task StableRefundPagesReturnEachRequestExactlyOnce() => A3World.Run(async w =>
    {
        var expected = await Refunds(w);
        var found = new List<Guid>();
        string? cursor = null;
        for (var i = 0; i < 4; i++)
        {
            var p = await w.Get<RefundPage>(w.Second, "refunds?limit=1" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
            found.AddRange(p.Items.Select(x => x.Id));
            cursor = p.NextCursor;
            if (cursor is null) break;
        }
        Assert.Null(cursor);
        Assert.Equal(expected.Select(x => x.Id).Reverse(), found);
    });

    [PostgresFact]
    public Task ReconciliationCursorFromAnotherCityMustBeRejected() => A4World.Run(async w =>
    {
        var far = w.Cities[1].TopUp;
        await using var db = w.Db();
        var row = await db.Set<ProviderRecord>().SingleAsync(x => x.OperationId == far);
        var cursor = Cursor(row.RecordedAt, far);
        var (status, _) = await w.Status(w.Near1, HttpMethod.Get, "reconciliations?limit=1&cursor=" + cursor);
        Assert.Equal(400, status);
    });

    [PostgresFact]
    public Task ReconciliationCursorWithUnknownIdMustBeRejected() => A4World.Run(async w =>
    {
        var (status, _) = await w.Status(w.Near1, HttpMethod.Get,
            "reconciliations?limit=1&cursor=" + Cursor(w.Clock.Now, Guid.NewGuid()));
        Assert.Equal(400, status);
    });

    [PostgresFact]
    public Task ReconciliationCursorWithEmptyIdMustBeRejected() => A4World.Run(async w =>
    {
        var (status, _) = await w.Status(w.Owner, HttpMethod.Get,
            "reconciliations?limit=1&cursor=" + Cursor(w.Clock.Now, Guid.Empty));
        Assert.Equal(400, status);
    });

    [PostgresFact]
    public Task ReconciliationRejectsOrIgnoresAlteredCursorTimestamp() => A4World.Run(async w =>
    {
        var first = await w.Get<ReconciliationPage>(w.Owner, "reconciliations?limit=1");
        var anchor = Assert.Single(first.Items).Id;
        Assert.NotNull(first.NextCursor);
        await using var db = w.Db();
        var row = await db.Set<ProviderRecord>().SingleAsync(x => x.OperationId == anchor);
        var correct = await w.Get<ReconciliationPage>(w.Owner, "reconciliations?limit=100&cursor=" + first.NextCursor);
        var changed = Cursor(row.RecordedAt.AddDays(1), anchor);
        using var response = await w.Send(w.Owner, HttpMethod.Get, "reconciliations?limit=100&cursor=" + changed);
        if (response.StatusCode == HttpStatusCode.BadRequest) return;
        var page = await w.Ok<ReconciliationPage>(Task.FromResult(response));
        Assert.Equal(correct.Items.Select(x => x.Id), page.Items.Select(x => x.Id));
    });

    [PostgresFact]
    public Task PayoutMethodsNeverExposeUnmaskedAccountNumber() => A3World.Run(async w =>
    {
        var ids = await Accounts(w, 2);
        using var response = await w.Send(w.Captain, HttpMethod.Get, "payout-methods?limit=100");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        Assert.DoesNotContain("+967771234560", body);
        Assert.DoesNotContain("+967771234561", body);
        Assert.Equal(2, w.Wire.Decode<PayoutMethodPage>(body).Items.Count);
        Assert.Equal(2, ids.Length);
    });
}
