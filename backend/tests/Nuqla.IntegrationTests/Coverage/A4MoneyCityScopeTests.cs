using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Nuqla.Api.Composition;
using Nuqla.Api.Http;
using Nuqla.Api.Payments;
using Nuqla.Api.Profiles;
using Nuqla.Api.Trips;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Finance;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;
using Nuqla.Infrastructure.Wallets;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Round four, topic A: the city boundary of money. Two cities, each with its own zone, rider, captain and
/// completed trips, and each with live money in it: a wallet top-up, a fare paid from the wallet, a pending refund,
/// a pending withdrawal, a provider record to reconcile, a cash settlement and a pending settlement approval. A staff
/// member of one city, with every permission, neither sees nor counts nor reads nor changes the other city's money;
/// the owner sees both; a staff member with no city sees nothing scoped. Every test drives the real host over HTTP
/// on its own PostgreSQL database and reads the rows back. Fixture people are invented.</summary>
public sealed class A4MoneyCityScopeTests
{
    private static Money Yer(long rials) => new(rials * 100, "YER");

    [PostgresFact]
    public Task PaymentsOfAnotherCityAreNeitherListedReadNorReceiptedAndTheOwnerSeesBoth() => A4World.Run(async w =>
    {
        var (near, far) = (w.Cities[0], w.Cities[1]);
        var nearIds = new[] { near.TopUp, near.Fare }; var farIds = new[] { far.TopUp, far.Fare };
        A4World.Sees(await w.Text(w.Near1, "payments?limit=100"), nearIds, farIds, "near payments");
        A4World.Sees(await w.Text(w.Far1, "payments?limit=100"), farIds, nearIds, "far payments");
        A4World.Sees(await w.Text(w.Owner, "payments?limit=100"), [.. nearIds, .. farIds], [], "owner payments");
        foreach (var id in farIds)
        {
            await w.Hidden(w.Near1, $"payments/{id}");
            await w.Hidden(w.Near1, $"payments/{id}/receipt");
            Assert.Equal(id, (await w.Get<PaymentIntent>(w.Far1, $"payments/{id}")).Id);
            Assert.Equal(id, (await w.Get<PaymentIntent>(w.Owner, $"payments/{id}")).Id);
        }
        Assert.Equal(far.Fare, (await w.Get<PaymentReceipt>(w.Far1, $"payments/{far.Fare}/receipt")).PaymentId);
        Assert.Equal(near.Fare, (await w.Get<PaymentReceipt>(w.Near1, $"payments/{near.Fare}/receipt")).PaymentId);
    });

    [PostgresFact]
    public Task PaymentSummaryTotalsOnlyTheStaffCityAndTheOwnerTotalsBoth() => A4World.Run(async w =>
    {
        // Each city today: its rider's top-up, the fare paid from the wallet and the cash trip confirmed.
        async Task<(long, int)> Totals(UserAccount who)
        {
            var s = await w.Get<PaymentOperationsSummary>(who, "payments/summary");
            return (s.Providers.Sum(p => p.Amount.MinorUnits) / 100, s.RefundCount);
        }
        Assert.Equal((5000 + 1000 + 1000, 1), await Totals(w.Near1));
        Assert.Equal((6000 + 2000 + 2000, 1), await Totals(w.Far1));
        Assert.Equal((7000 + 10000, 2), await Totals(w.Owner));
    });

    [PostgresFact]
    public Task RefundOfAnotherCityIsNeitherListedNorRequestedNorDecidedAndTheRiderIsCreditedOnlyByItsOwnCity() => A4World.Run(async w =>
    {
        var (near, far) = (w.Cities[0], w.Cities[1]);
        A4World.Sees(await w.Text(w.Near1, "refunds?limit=100"), [near.Refund], [far.Refund], "near refunds");
        A4World.Sees(await w.Text(w.Far1, "refunds?limit=100"), [far.Refund], [near.Refund], "far refunds");
        A4World.Sees(await w.Text(w.Owner, "refunds?limit=100"), [near.Refund, far.Refund], [], "owner refunds");
        var balance = await w.Balance(far.Rider);
        await using (var db = w.Db())
            Assert.Equal(1, await db.Set<Domain.Payments.RefundRequest>().CountAsync(r => r.PaymentId == far.Fare));
        // A new refund on the other city's fare is refused and writes nothing.
        await w.Hidden(w.Near1, "refunds", HttpMethod.Post, new RefundRequest(far.Fare, Yer(100), "wrong_amount", "original"));
        // Neither approval nor rejection reaches the other city's refund.
        await w.Hidden(w.Near2, $"refunds/{far.Refund}/decision", HttpMethod.Post, new Decision("approve"), 1);
        await w.Hidden(w.Near2, $"refunds/{far.Refund}/decision", HttpMethod.Post, new Decision("reject", "not_justified"), 1);
        await using (var db = w.Db())
        {
            var row = await db.Set<Domain.Payments.RefundRequest>().AsNoTracking().SingleAsync(r => r.Id == far.Refund);
            Assert.Equal((RefundStatus.Pending, 1L, (Guid?)null), (row.Status, row.Version, row.DecidedBy));
            Assert.Equal(1, await db.Set<Domain.Payments.RefundRequest>().CountAsync(r => r.PaymentId == far.Fare));
            Assert.Equal(0, await db.Set<PaymentOperation>().CountAsync(p => p.ParentId == far.Fare && p.Kind == PaymentKind.Refund));
            Assert.Equal(0, await db.Set<WalletPosting>().CountAsync(p => p.Kind == WalletPostingKind.Refund && p.ToOwnerId == far.Rider.Id));
        }
        Assert.Equal(balance, await w.Balance(far.Rider));
        // The city's own second person may approve it, and the rider is credited once.
        // A refund to the wallet completes at once.
        Assert.Equal("succeeded", (await w.Post<Refund>(w.Far2, $"refunds/{far.Refund}/decision", new Decision("approve"), 1)).Status);
        Assert.Equal(balance + 300, await w.Balance(far.Rider));
        await using (var db = w.Db())
            Assert.Equal(1, await db.Set<WalletPosting>().CountAsync(p => p.Kind == WalletPostingKind.Refund && p.ToOwnerId == far.Rider.Id));
        await w.Balanced();
    });

    [PostgresFact]
    public Task WithdrawalOfAnotherCityIsNeitherListedReadNorDecidedAndItsHoldStaysUntilItsOwnCityPays() => A4World.Run(async w =>
    {
        var (near, far) = (w.Cities[0], w.Cities[1]);
        A4World.Sees(await w.Text(w.Near1, "withdrawals?limit=100"), [near.Withdrawal], [far.Withdrawal], "near withdrawals");
        A4World.Sees(await w.Text(w.Far1, "withdrawals?limit=100"), [far.Withdrawal], [near.Withdrawal], "far withdrawals");
        A4World.Sees(await w.Text(w.Owner, "withdrawals?limit=100"), [near.Withdrawal, far.Withdrawal], [], "owner withdrawals");
        await w.Hidden(w.Near1, $"withdrawals/{far.Withdrawal}");
        var held = await w.Get<Wallet>(far.Captain, "wallet");
        Assert.Equal((Yer(1300), Yer(500)), (held.Available, held.Held));
        await w.Hidden(w.Near1, $"withdrawals/{far.Withdrawal}/decision", HttpMethod.Post, new Decision("approve"), 1);
        await w.Hidden(w.Near1, $"withdrawals/{far.Withdrawal}/decision", HttpMethod.Post, new Decision("reject", "needs_review"), 1);
        w.Clock.Now = w.Clock.Now.AddSeconds(4); await w.Work();
        await using (var db = w.Db())
        {
            var row = await db.Set<PayoutRequest>().AsNoTracking().SingleAsync(p => p.Id == far.Withdrawal);
            Assert.Equal((PayoutStatus.Pending, 1L, (Guid?)null), (row.Status, row.Version, row.DecidedBy));
            Assert.Equal(0, await db.Set<WalletPosting>().CountAsync(p => (p.Kind == WalletPostingKind.Payout || p.Kind == WalletPostingKind.Release) && p.ReferenceId == far.Withdrawal));
        }
        var after = await w.Get<Wallet>(far.Captain, "wallet");
        Assert.Equal((held.Available, held.Held), (after.Available, after.Held));
        // Its own city pays it, once.
        await w.Post<Withdrawal>(w.Far1, $"withdrawals/{far.Withdrawal}/decision", new Decision("approve"), 1);
        w.Clock.Now = w.Clock.Now.AddSeconds(4); await w.Work();
        Assert.Equal("succeeded", (await w.Get<Withdrawal>(far.Captain, $"withdrawals/{far.Withdrawal}")).Status);
        var paid = await w.Get<Wallet>(far.Captain, "wallet");
        Assert.Equal((Yer(1300), Yer(0)), (paid.Available, paid.Held));
        await using (var db = w.Db())
            Assert.Equal(1, await db.Set<WalletPosting>().CountAsync(p => p.Kind == WalletPostingKind.Payout && p.ReferenceId == far.Withdrawal));
        await w.Balanced();
    });

    [PostgresFact]
    public Task ReconciliationOfAnotherCityIsNeitherListedReadNorApproved() => A4World.Run(async w =>
    {
        var (near, far) = (w.Cities[0], w.Cities[1]);
        A4World.Sees(await w.Text(w.Near1, "reconciliations?limit=100"), [near.TopUp], [far.TopUp], "near reconciliations");
        A4World.Sees(await w.Text(w.Far1, "reconciliations?limit=100"), [far.TopUp], [near.TopUp], "far reconciliations");
        A4World.Sees(await w.Text(w.Owner, "reconciliations?limit=100"), [near.TopUp, far.TopUp], [], "owner reconciliations");
        await w.Hidden(w.Near1, $"reconciliations/{far.TopUp}");
        var before = await w.Get<Reconciliation>(w.Far1, $"reconciliations/{far.TopUp}");
        Assert.Equal("matched", before.Status);
        await w.Hidden(w.Near1, $"reconciliations/{far.TopUp}/decision", HttpMethod.Post, new Decision("approve"), before.Version);
        await using (var db = w.Db())
        {
            var row = await db.Set<ProviderRecord>().AsNoTracking().SingleAsync(r => r.OperationId == far.TopUp);
            Assert.Equal((before.Version, (Guid?)null, (DateTimeOffset?)null), (row.Version, row.ApprovedBy, row.ApprovedAt));
        }
        Assert.Equal(before, await w.Get<Reconciliation>(w.Far1, $"reconciliations/{far.TopUp}"));
        // Its own city approves it, once.
        Assert.Equal("approved", (await w.Post<Reconciliation>(w.Far1, $"reconciliations/{far.TopUp}/decision", new Decision("approve"), before.Version)).Status);
        await using (var db = w.Db())
            Assert.Equal(w.Far1.Id, (await db.Set<ProviderRecord>().AsNoTracking().SingleAsync(r => r.OperationId == far.TopUp)).ApprovedBy);
    });

    [PostgresFact]
    public Task CashSettlementOfAnotherCityIsNeitherListedReadProposedNorCollected() => A4World.Run(async w =>
    {
        var (near, far) = (w.Cities[0], w.Cities[1]);
        A4World.Sees(await w.Text(w.Near1, "settlements?limit=100"), [near.Settlement], [far.Settlement], "near settlements");
        A4World.Sees(await w.Text(w.Far1, "settlements?limit=100"), [far.Settlement], [near.Settlement], "far settlements");
        A4World.Sees(await w.Text(w.Owner, "settlements?limit=100"), [near.Settlement, far.Settlement], [], "owner settlements");
        // Naming the other city's captain does not widen the list.
        A4World.Sees(await w.Text(w.Near1, $"settlements?limit=100&captainId={far.Captain.Id}"), [], [far.Settlement], "near by captain");
        await w.Hidden(w.Near1, $"settlements/{far.Settlement}");
        // The far approval waiting from the seed is decided by the far city: the settlement is approved, version 2.
        var waiting = await w.Get<Approval>(w.Far2, $"approvals/{far.Approval}");
        Assert.Equal("approved", (await w.Post<Approval>(w.Far2, $"approvals/{far.Approval}/decision", new ApprovalConfirmation("approve", waiting.CommandDigest), 1)).Status);
        var approved = await w.Get<Settlement>(w.Far1, $"settlements/{far.Settlement}");
        Assert.Equal(("approved", 2L), (approved.Status, approved.Version));
        // Another city may neither propose it again nor record the captain's payment.
        await w.Hidden(w.Near1, $"settlements/{far.Settlement}/approval-requests", HttpMethod.Post, new SettlementDecision("approve"), 1);
        var pay = new SettlementDecision("approve", ExternalReference: "TRX-40001", CollectionMethod: "transfer");
        await w.Hidden(w.Near1, $"settlements/{far.Settlement}/decision", HttpMethod.Post, pay, 2);
        await using (var db = w.Db())
        {
            Assert.Equal(1, await db.Set<CashSettlementApproval>().CountAsync(a => a.SettlementId == far.Settlement));
            Assert.Equal(0, await db.Set<CashRemittance>().CountAsync(r => r.SettlementId == far.Settlement));
            Assert.Equal(0, await db.Set<AuditEntry>().CountAsync(a => a.ResourceId == far.Settlement && a.Action == "settlement.collect"));
        }
        Assert.Equal(approved, await w.Get<Settlement>(w.Far1, $"settlements/{far.Settlement}"));
        // Its own city records it, once.
        Assert.Equal("paid", (await w.Post<Settlement>(w.Far1, $"settlements/{far.Settlement}/decision", pay, 2)).Status);
        await using (var db = w.Db())
            Assert.Equal(1, await db.Set<CashRemittance>().CountAsync(r => r.SettlementId == far.Settlement));
    });

    [PostgresFact]
    public Task SettlementApprovalOfAnotherCityIsNeitherListedReadNorDecided() => A4World.Run(async w =>
    {
        var (near, far) = (w.Cities[0], w.Cities[1]);
        A4World.Sees(await w.Text(w.Near2, "approvals?limit=100"), [near.Approval], [far.Approval], "near approvals");
        A4World.Sees(await w.Text(w.Far2, "approvals?limit=100"), [far.Approval], [near.Approval], "far approvals");
        A4World.Sees(await w.Text(w.Owner, "approvals?limit=100"), [near.Approval, far.Approval], [], "owner approvals");
        await w.Hidden(w.Near2, $"approvals/{far.Approval}");
        var waiting = await w.Get<Approval>(w.Far2, $"approvals/{far.Approval}");
        // The exact digest is known, and still neither approval nor rejection reaches it.
        await w.Hidden(w.Near2, $"approvals/{far.Approval}/decision", HttpMethod.Post, new ApprovalConfirmation("approve", waiting.CommandDigest), 1);
        await w.Hidden(w.Near2, $"approvals/{far.Approval}/decision", HttpMethod.Post, new ApprovalConfirmation("reject", waiting.CommandDigest), 1);
        await using (var db = w.Db())
        {
            Assert.Equal(0, await db.Set<CashSettlementApprovalDecision>().CountAsync(d => d.ApprovalId == far.Approval));
            Assert.Equal(0, await db.Set<AuditEntry>().CountAsync(a => a.ResourceId == far.Settlement && (a.Action == "settlement.approve" || a.Action == "settlement.reject")));
        }
        Assert.Equal(waiting, await w.Get<Approval>(w.Far2, $"approvals/{far.Approval}"));
        Assert.Equal(("pending", 1L), (await w.Get<Settlement>(w.Far1, $"settlements/{far.Settlement}")) is var s ? (s.Status, s.Version) : default);
        // Its own city's second person decides it, once.
        Assert.Equal("approved", (await w.Post<Approval>(w.Far2, $"approvals/{far.Approval}/decision", new ApprovalConfirmation("approve", waiting.CommandDigest), 1)).Status);
        await using (var db = w.Db())
            Assert.Equal(1, await db.Set<CashSettlementApprovalDecision>().CountAsync(d => d.ApprovalId == far.Approval));
    });

    [PostgresFact]
    public Task FinancialDashboardCountsOnlyTheStaffCityAndAnotherCityCannotBeAskedFor() => A4World.Run(async w =>
    {
        var (near, far) = (w.Cities[0], w.Cities[1]);
        // A city's money today: the cash trip, a tenth of it for the company and still owed in the settlement, and the
        // refund still waiting. The wallet fare is not yet revenue here: the dashboard counts electronic money only once
        // a captain earning is recorded for it (FinanceService.RecordEarningAsync), which this fixture does not do.
        static (long, long, long, long, long, int) Of(FinancialDashboard d) =>
            (d.Revenue.MinorUnits / 100, d.Commission.MinorUnits / 100, d.Cash.MinorUnits / 100, d.Electronic.MinorUnits / 100, d.PendingSettlement.MinorUnits / 100, d.PendingRefunds);
        Assert.Equal((1000L, 100L, 1000L, 0L, 100L, 1), Of(await w.Get<FinancialDashboard>(w.Near1, "dashboard/financial")));
        Assert.Equal((2000L, 200L, 2000L, 0L, 200L, 1), Of(await w.Get<FinancialDashboard>(w.Far1, "dashboard/financial")));
        Assert.Equal((3000L, 300L, 3000L, 0L, 300L, 2), Of(await w.Get<FinancialDashboard>(w.Owner, "dashboard/financial")));
        // The owner may narrow to one city; a city's staff may not ask for another.
        Assert.Equal((2000L, 200L, 2000L, 0L, 200L, 1), Of(await w.Get<FinancialDashboard>(w.Owner, $"dashboard/financial?cityId={far.Id}")));
        Assert.Equal((1000L, 100L, 1000L, 0L, 100L, 1), Of(await w.Get<FinancialDashboard>(w.Near1, $"dashboard/financial?cityId={near.Id}")));
        await w.Hidden(w.Near1, $"dashboard/financial?cityId={far.Id}");
        await w.Hidden(w.Far1, $"dashboard/financial?cityId={near.Id}");
    });

    [PostgresFact]
    public Task StaffWithoutACitySeeNoMoneyAndChangeNone() => A4World.Run(async w =>
    {
        var all = w.Cities.SelectMany(c => new[] { c.TopUp, c.Fare, c.Refund, c.Withdrawal, c.Settlement, c.Approval }).ToArray();
        foreach (var list in new[] { "payments", "refunds", "withdrawals", "reconciliations", "settlements", "approvals" })
        {
            var (s, body) = await w.Status(w.NoCity, HttpMethod.Get, $"{list}?limit=100");
            Assert.True(s is 200 or 403, $"nocity {list}: {s} {body}");
            if (s == 200) A4World.Sees(body, [], all, "nocity " + list);
        }
        var (ss, summary) = await w.Status(w.NoCity, HttpMethod.Get, "payments/summary");
        Assert.True(ss == 403 || ss == 200 && w.Wire.Decode<PaymentOperationsSummary>(summary) is var p && p.Providers.All(x => x.Amount.MinorUnits == 0) && p.RefundCount == 0, $"nocity summary: {ss} {summary}");
        var (ds, board) = await w.Status(w.NoCity, HttpMethod.Get, "dashboard/financial");
        Assert.True(ds == 403 || ds == 200 && w.Wire.Decode<FinancialDashboard>(board) is var d && d.Revenue.MinorUnits == 0 && d.PendingSettlement.MinorUnits == 0, $"nocity dashboard: {ds} {board}");
        var near = w.Cities[0];
        foreach (var path in new[] { $"payments/{near.Fare}", $"payments/{near.Fare}/receipt", $"payments/{near.TopUp}", $"withdrawals/{near.Withdrawal}",
                     $"reconciliations/{near.TopUp}", $"settlements/{near.Settlement}", $"approvals/{near.Approval}" })
            await w.Hidden(w.NoCity, path);
        var digest = (await w.Get<Approval>(w.Near2, $"approvals/{near.Approval}")).CommandDigest;
        await w.Hidden(w.NoCity, "refunds", HttpMethod.Post, new RefundRequest(near.Fare, Yer(100), "wrong_amount", "original"));
        await w.Hidden(w.NoCity, $"refunds/{near.Refund}/decision", HttpMethod.Post, new Decision("approve"), 1);
        await w.Hidden(w.NoCity, $"withdrawals/{near.Withdrawal}/decision", HttpMethod.Post, new Decision("approve"), 1);
        await w.Hidden(w.NoCity, $"reconciliations/{near.TopUp}/decision", HttpMethod.Post, new Decision("approve"), 1);
        await w.Hidden(w.NoCity, $"approvals/{near.Approval}/decision", HttpMethod.Post, new ApprovalConfirmation("approve", digest), 1);
        await w.Hidden(w.NoCity, $"settlements/{near.Settlement}/approval-requests", HttpMethod.Post, new SettlementDecision("approve"), 1);
        await w.Hidden(w.NoCity, $"settlements/{near.Settlement}/decision", HttpMethod.Post, new SettlementDecision("approve", ExternalReference: "TRX-40002", CollectionMethod: "transfer"), 1);
        await using var db = w.Db();
        Assert.Equal(1, await db.Set<Domain.Payments.RefundRequest>().CountAsync(r => r.PaymentId == near.Fare));
        Assert.Equal(RefundStatus.Pending, (await db.Set<Domain.Payments.RefundRequest>().AsNoTracking().SingleAsync(r => r.Id == near.Refund)).Status);
        Assert.Equal(PayoutStatus.Pending, (await db.Set<PayoutRequest>().AsNoTracking().SingleAsync(p => p.Id == near.Withdrawal)).Status);
        Assert.Null((await db.Set<ProviderRecord>().AsNoTracking().SingleAsync(r => r.OperationId == near.TopUp)).ApprovedAt);
        Assert.Equal(0, await db.Set<CashSettlementApprovalDecision>().CountAsync());
        Assert.Equal(1, await db.Set<CashSettlementApproval>().CountAsync(a => a.SettlementId == near.Settlement));
        Assert.Equal(0, await db.Set<CashRemittance>().CountAsync());
        Assert.Equal(0, await db.Set<AuditEntry>().CountAsync(a => a.ActorId == w.NoCity.Id));
        await w.Balanced();
    });
}

/// <summary>One city's people and money, as seeded by <see cref="A4World"/>.</summary>
internal sealed record A4City(Guid Id, UserAccount Rider, UserAccount Captain, List<Guid> Trips)
{
    public Guid TopUp { get; set; }
    public Guid Fare { get; set; }
    public Guid Refund { get; set; }
    public Guid Withdrawal { get; set; }
    public Guid Settlement { get; set; }
    public Guid Approval { get; set; }
}

/// <summary>The host of A3World over two cities. The first city charges 1,000 rials a trip, the second 2,000, a tenth
/// for the company. In each: the rider tops up (5,000 / 6,000), pays the second trip from the wallet, the city's first
/// staff member asks for a 300-rial refund of it, the captain asks to withdraw 500, the captain confirms the cash of the
/// first trip, which becomes a settlement, and the city's first staff member proposes its approval. Staff: two of
/// each city, the owner (every city) and one with every permission and no city.</summary>
internal sealed class A4World
{
    public required TestClock Clock { get; init; }
    public required DbContextOptions<NuqlaDbContext> Options { get; init; }
    public required HttpClient Client { get; init; }
    public required WebApplication App { get; init; }
    public required WireValidator Wire { get; init; }
    public required Dictionary<Guid, string> Tokens { get; init; }
    public required UserAccount Owner { get; init; }
    public required UserAccount Near1 { get; init; }
    public required UserAccount Near2 { get; init; }
    public required UserAccount Far1 { get; init; }
    public required UserAccount Far2 { get; init; }
    public required UserAccount NoCity { get; init; }
    public required A4City[] Cities { get; init; }
    public NuqlaDbContext Db() => new(Options);

    public async Task<HttpResponseMessage> Send(UserAccount who, HttpMethod method, string path, object? body = null, long? version = null)
    {
        using var request = new HttpRequestMessage(method, "/api/v1/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Tokens[who.Id]);
        if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", "a4-" + Guid.NewGuid().ToString("N"));
        if (version is { } v) request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        return await Client.SendAsync(request);
    }

    public async Task<(int, string)> Status(UserAccount who, HttpMethod method, string path, object? body = null, long? version = null)
    {
        using var response = await Send(who, method, path, body, version);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    public async Task<T> Ok<T>(Task<HttpResponseMessage> pending)
    {
        using var response = await pending; var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
        return Wire.Decode<T>(text);
    }

    public Task<T> Get<T>(UserAccount who, string path) => Ok<T>(Send(who, HttpMethod.Get, path));
    public Task<T> Post<T>(UserAccount who, string path, object body, long? version = null) => Ok<T>(Send(who, HttpMethod.Post, path, body, version));

    public async Task<string> Text(UserAccount who, string path)
    {
        var (s, body) = await Status(who, HttpMethod.Get, path);
        Assert.True(s == 200, $"GET {path}: {s} {body}");
        return body;
    }

    /// <summary>Refused as out of reach: 403 or 404, never a 2xx, a 409 that admits the record, or a 500.</summary>
    public async Task Hidden(UserAccount who, string path, HttpMethod? method = null, object? body = null, long? version = null)
    {
        method ??= HttpMethod.Get;
        var (s, text) = await Status(who, method, path, body, version);
        Assert.True(s is 403 or 404, $"{method} {path}: expected 403/404, got {s} {text}");
    }

    /// <summary>Sees exactly the expected ids among the given ones.</summary>
    public static void Sees(string body, IEnumerable<Guid> visible, IEnumerable<Guid> hidden, string what)
    {
        foreach (var id in visible) Assert.True(body.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase), $"{what}: {id} missing from {body}");
        foreach (var id in hidden) Assert.False(body.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase), $"{what}: {id} leaked in {body}");
    }

    public async Task<long> Balance(UserAccount who) => (await Get<Wallet>(who, "wallet")).Available.MinorUnits / 100;
    public async Task Work() { await using var scope = App.Services.CreateAsyncScope(); await scope.ServiceProvider.GetRequiredService<PaymentSettlement>().AdvanceAllAsync(default); }

    public async Task Balanced()
    {
        await using var db = Db();
        Assert.True((await new WalletReconciliationService(db).ReconcileAsync(default)).Balanced);
    }

    private async Task SeedAsync(DateTimeOffset periodFrom)
    {
        var staff = new[] { Near1, Far1 };
        var funds = new long[] { 5000, 6000 }; var fares = new long[] { 1000, 2000 };
        var jawali = (await Get<RiderPaymentProviderPage>(Cities[0].Rider, "payment-providers/available")).Items[0].Id;
        for (var i = 0; i < 2; i++)
        {
            var c = Cities[i];
            var quote = await Post<TopUpQuote>(c.Rider, "wallet/top-up-quotes", new TopUpQuoteRequest(new(funds[i] * 100, "YER"), jawali));
            c.TopUp = (await Post<PaymentIntent>(c.Rider, "wallet/top-ups", new TopUpRequest(quote.Id))).Id;
            Clock.Now = Clock.Now.AddSeconds(4);
            Assert.Equal("succeeded", (await Get<PaymentIntent>(c.Rider, $"payments/{c.TopUp}")).Status);
            c.Fare = (await Post<PaymentIntent>(c.Rider, "payments", new PaymentRequest(c.Trips[1], PaymentSettlement.WalletProvider, new(fares[i] * 100, "YER")))).Id;
            Assert.Equal(funds[i] - fares[i], await Balance(c.Rider));
            c.Refund = (await Post<Refund>(staff[i], "refunds", new RefundRequest(c.Fare, new(30_000, "YER"), "wrong_amount", "original"))).Id;
            var account = await Post<PayoutMethod>(c.Captain, "payout-methods", new PayoutMethodInput(jawali, "+96777123456" + i));
            c.Withdrawal = (await Post<Withdrawal>(c.Captain, "withdrawals", new WithdrawalRequest(new(50_000, "YER"), account.Id))).Id;
            await Ok<TripCashConfirmation>(Send(c.Captain, HttpMethod.Post, $"trips/{c.Trips[0]}/cash-confirmation", version: 5));
        }
        await Work();
        Clock.Now = Clock.Now.AddMinutes(1);
        await using (var scope = App.Services.CreateAsyncScope())
            foreach (var c in Cities)
                c.Settlement = (await scope.ServiceProvider.GetRequiredService<CashSettlementDraftService>().PrepareAsync(c.Captain.Id, periodFrom, Clock.Now, default)).Id;
        for (var i = 0; i < 2; i++)
            Cities[i].Approval = (await Post<Approval>(staff[i], $"settlements/{Cities[i].Settlement}/approval-requests", new SettlementDecision("approve"), 1)).Id;
    }

    public static async Task Run(Func<A4World, Task> test)
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_cov_a4_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero) };
        var cityIds = new[] { global::RouteRegistrationTests.TestCity, Guid.NewGuid() };
        string[] all = OperationAuthorization.AllControlPermissions();
        UserAccount Control(string name)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null); account.SetPermissions(all);
            return account;
        }
        UserAccount Person(string role, string name) { var a = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), role, clock.Now); a.UpdateProfile(name, null, null); return a; }
        var owner = Control("owner"); var near1 = Control("near1"); var near2 = Control("near2"); var far1 = Control("far1"); var far2 = Control("far2"); var nocity = Control("nocity");
        var cities = new[]
        {
            new A4City(cityIds[0], Person("rider", "راكب أول"), Person("captain", "كابتن أول"), []),
            new A4City(cityIds[1], Person("rider", "راكب ثان"), Person("captain", "كابتن ثان"), []),
        };
        var settings = global::RouteRegistrationTests.QualificationSettings();
        global::RouteRegistrationTests.EnableDocuments(settings); global::RouteRegistrationTests.EnableJoining(settings); global::RouteRegistrationTests.EnablePayments(settings);
        settings["CashCycle:Cities:1:Id"] = cityIds[1].ToString(); settings["CashCycle:Cities:1:Name"] = "عدن";
        var start = clock.Now.AddHours(-1);
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, near1, near2, far1, far2, nocity);
                db.AddRange(cities.SelectMany(c => new[] { c.Rider, c.Captain }));
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", all, clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 2)).Id;
                foreach (var (member, home) in new[] { (near1, cityIds[0]), (near2, cityIds[0]), (far1, cityIds[1]), (far2, cityIds[1]) })
                    db.Add(new StaffAssignment(member.Id, role, home, member.FullName + "@example.test", owner.Id, clock.Now));
                for (var c = 0; c < 2; c++)
                {
                    var city = cities[c]; var zone = Guid.NewGuid();
                    var (lat, lng) = c == 0 ? (15.2, 44.1) : (14.2, 43.1);
                    db.Add(new CaptainRegistrationRecord(city.Captain.Id, city.Id, clock.Now));
                    await using (var work = await new EfUnitOfWork(db).BeginAsync("coverage-a4", default))
                    {
                        new ZoneRepository(db).Add(new(zone, city.Id, c == 0 ? "حدة" : "كريتر", [new(lat, lng), new(lat, lng + 0.3), new(lat + 0.3, lng + 0.3), new(lat + 0.3, lng)], true, 10_000, 1));
                        await work.CommitAsync(default);
                    }
                    var tariff = new FareTariff(Guid.NewGuid(), zone, Guid.NewGuid(), 1, (c + 1) * 100_000, 0, 0, 0, 0, 10_000, 1000, start, true);
                    db.Add(tariff);
                    for (var i = 0; i < 3; i++)
                    {
                        var at = start.AddMinutes(i * 10); var id = Guid.NewGuid();
                        var quote = FareCalculator.Issue(city.Rider.Id, Guid.NewGuid(), Guid.NewGuid(), zone, tariff.CategoryId, 4, 1500, 90, false, tariff, at, TimeSpan.FromMinutes(5));
                        quote.BindRouteEvidence(new(zone, 1, 10_000, zone, 1, 10_000, 1, lat + 0.15, lng + 0.1, lat + 0.2, lng + 0.2, at));
                        db.Add(new FareQuotePresentation(quote, new(new(quote.PickupId, "Pickup", "Pickup", lat + 0.15, lng + 0.1), new(quote.DestinationId, "Destination", "Destination", lat + 0.2, lng + 0.2), "اقتصادي", 35, 60)));
                        quote.MarkConsumed(id, at.AddSeconds(1));
                        var trip = TripLifecycle.CreateSearching(id, city.Rider.Id, InitialCashPolicy.MethodId, quote);
                        trip.Assign(1, city.Captain.Id, Guid.NewGuid(), at.AddSeconds(2)); trip.MarkArrived(2, city.Captain.Id, at.AddSeconds(3)); trip.MarkStarted(3, city.Captain.Id, at.AddSeconds(4));
                        trip.MarkCompleted(4, city.Captain.Id, new(id, 4, Guid.NewGuid(), Guid.NewGuid(), 2500, 60, false, at.AddSeconds(94)), tariff, at.AddSeconds(94));
                        db.AddRange(quote, trip); city.Trips.Add(id);
                    }
                }
                await db.SaveChangesAsync();
            }
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            settings["ConnectionStrings:Nuqla"] = cs.ConnectionString;
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddNuqla();
            Nuqla.Api.Fleet.FleetEndpoints.AddFleetCatalog(builder.Services);
            Nuqla.Api.Support.SupportServiceRegistration.AddSupportRepository(builder.Services);
            builder.Services.RemoveAll<TimeProvider>();
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddScoped<TripReadService>();
            builder.Services.AddScoped<WalletReadService>(); builder.Services.AddScoped<CashMethodCatalog>(); builder.Services.AddScoped<CashConfirmationService>();
            var composition = CashCycleComposition.Configure(builder);
            await using var app = builder.Build();
            app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
            composition.Map(app); Nuqla.Api.Wallets.WalletEndpoints.MapWalletReads(app); app.MapCashPaymentMethods();
            app.MapProfiles(); app.MapTripRead(); app.MapCashConfirmation();
            await app.StartAsync();
            var tokens = new Dictionary<Guid, string>();
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>(); var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
                foreach (var person in await db.Set<UserAccount>().ToListAsync()) tokens[person.Id] = sessions.Create(person).AccessToken;
                await db.SaveChangesAsync();
            }
            using var client = app.GetTestClient();
            var world = new A4World
            {
                Clock = clock, Options = options.Options, Client = client, App = app, Wire = WireValidator.FromEmbeddedContract(), Tokens = tokens,
                Owner = owner, Near1 = near1, Near2 = near2, Far1 = far1, Far2 = far2, NoCity = nocity, Cities = cities,
            };
            // Tips are given explicitly, never from a saved percentage.
            foreach (var c in cities) await world.Ok<Preferences>(world.Send(c.Rider, HttpMethod.Put, "me/preferences", new Preferences("ar", true, false, 0)));
            await world.SeedAsync(start.AddMinutes(-1));
            await test(world);
            await app.StopAsync();
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var db = Context(); await db.Database.EnsureDeletedAsync(); }
    }
}
