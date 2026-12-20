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
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;
using Nuqla.Infrastructure.Wallets;
using FareQuote = Nuqla.Domain.Pricing.FareQuote;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Round three, topic A: money sent twice, or twice at once, moves once; a refund never passes what was
/// captured; promotions written twice exist once; a coupon that does not apply is refused. Every test runs the real
/// host with the trial provider on its own PostgreSQL database and reads the rows or the API back. Fixture people
/// are invented.</summary>
public sealed class A3MoneyRepeatsAndRacesTests
{
    private static Money Yer(long rials) => new(rials * 100, "YER");

    [PostgresFact]
    public Task TopUpSentFiveTimesAtOnceWithOneKeyCreditsOnceAndAnotherQuoteUnderThatKeyIsRefused() => A3World.Run(async w =>
    {
        var jawali = await w.Provider();
        var q1 = await w.Post<TopUpQuote>(w.Rider, "wallet/top-up-quotes", new TopUpQuoteRequest(Yer(5000), jawali));
        var q2 = await w.Post<TopUpQuote>(w.Rider, "wallet/top-up-quotes", new TopUpQuoteRequest(Yer(3000), jawali));
        var key = A3World.NewKey();
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => w.Send(w.Rider, HttpMethod.Post, "wallet/top-ups", new TopUpRequest(q1.Id), key: key)));
        var ids = new List<Guid>();
        foreach (var a in answers) ids.Add((await w.Decode<PaymentIntent>(a)).Id);
        Assert.Single(ids.Distinct());
        await w.Refused(HttpStatusCode.Conflict, "idempotency_conflict", w.Send(w.Rider, HttpMethod.Post, "wallet/top-ups", new TopUpRequest(q2.Id), key: key));
        w.Clock.Now = w.Clock.Now.AddSeconds(4);
        Assert.Equal("succeeded", (await w.Get<PaymentIntent>(w.Rider, $"payments/{ids[0]}")).Status);
        await w.Work(); await w.Work();
        Assert.Equal(5000, await w.Balance(w.Rider));
        await using var db = w.Db();
        Assert.Equal(1, await db.Set<TopUp>().CountAsync(t => t.RiderId == w.Rider.Id && t.Status == TopUpStatus.Succeeded));
        Assert.Equal(TopUpStatus.Quoted, (await db.Set<TopUp>().SingleAsync(t => t.Id == q2.Id)).Status);
        Assert.Equal(1, await db.Set<WalletPosting>().CountAsync(p => p.Kind == WalletPostingKind.Funding && p.ToOwnerId == w.Rider.Id));
        await w.Balanced();
    });

    [PostgresFact]
    public Task FarePaidFourTimesAtOnceWithOneKeyDebitsTheWalletOnceAndAnotherTripUnderThatKeyIsRefused() => A3World.Run(async w =>
    {
        await w.Fund(5000);
        var key = A3World.NewKey();
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => w.Send(w.Rider, HttpMethod.Post, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, Yer(1000)), key: key)));
        var ids = new List<Guid>();
        foreach (var a in answers) ids.Add((await w.Decode<PaymentIntent>(a)).Id);
        Assert.Single(ids.Distinct());
        await w.Refused(HttpStatusCode.Conflict, "idempotency_conflict", w.Send(w.Rider, HttpMethod.Post, "payments", new PaymentRequest(w.Trips[1], PaymentSettlement.WalletProvider, Yer(1000)), key: key));
        // Without a tip the captain keeps the fare less the 10% commission.
        Assert.Equal((4000, 900), (await w.Balance(w.Rider), await w.Balance(w.Captain)));
        await using var db = w.Db();
        Assert.Equal(1, await db.Set<PaymentOperation>().CountAsync(p => p.TripId == w.Trips[0] && p.Kind == PaymentKind.Fare));
        Assert.Equal(0, await db.Set<PaymentOperation>().CountAsync(p => p.TripId == w.Trips[1]));
        Assert.Equal(1, await db.Set<WalletPosting>().CountAsync(p => p.Kind == WalletPostingKind.Payment && p.FromOwnerId == w.Rider.Id));
        await w.Balanced();
    });

    [PostgresFact]
    public Task TipSentTwiceWithOneKeyMovesOnceAndASecondTipForTheTripIsRefused() => A3World.Run(async w =>
    {
        await w.Fund(5000);
        await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, Yer(1000)));
        var key = A3World.NewKey();
        var answers = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => w.Send(w.Rider, HttpMethod.Post, "tips", new TipRequest(w.Trips[0], Yer(50)), key: key)));
        var ids = new List<Guid>();
        foreach (var a in answers) ids.Add((await w.Decode<PaymentIntent>(a)).Id);
        Assert.Single(ids.Distinct());
        await w.Refused(HttpStatusCode.Conflict, "idempotency_conflict", w.Send(w.Rider, HttpMethod.Post, "tips", new TipRequest(w.Trips[0], Yer(60)), key: key));
        await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.Rider, HttpMethod.Post, "tips", new TipRequest(w.Trips[0], Yer(50))));
        Assert.Equal((3950, 950), (await w.Balance(w.Rider), await w.Balance(w.Captain)));
        await using var db = w.Db();
        Assert.Equal(1, await db.Set<PaymentOperation>().CountAsync(p => p.TripId == w.Trips[0] && p.Kind == PaymentKind.Tip));
        await w.Balanced();
    });

    [PostgresFact]
    public Task TransferSentThreeTimesAtOnceWithOneKeyMovesOnceAndAnotherQuoteUnderThatKeyIsRefused() => A3World.Run(async w =>
    {
        await w.Fund(5000);
        var q1 = await w.Post<TransferQuote>(w.Rider, "wallet/transfer-quotes", new TransferQuoteRequest(w.Friend.Phone, Yer(500)));
        var q2 = await w.Post<TransferQuote>(w.Rider, "wallet/transfer-quotes", new TransferQuoteRequest(w.Friend.Phone, Yer(700)));
        var key = A3World.NewKey();
        var answers = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => w.Send(w.Rider, HttpMethod.Post, "wallet/transfers", new TransferRequest(q1.Id), key: key)));
        foreach (var a in answers) Assert.Equal("completed", (await w.Decode<TransferReceipt>(a)).Status);
        await w.Refused(HttpStatusCode.Conflict, "idempotency_conflict", w.Send(w.Rider, HttpMethod.Post, "wallet/transfers", new TransferRequest(q2.Id), key: key));
        Assert.Equal((4500, 500), (await w.Balance(w.Rider), await w.Balance(w.Friend)));
        await using var db = w.Db();
        Assert.Equal(1, await db.Set<WalletTransfer>().CountAsync(t => t.SenderId == w.Rider.Id && t.CompletedAt != null));
        Assert.Equal(1, await db.Set<WalletPosting>().CountAsync(p => p.Kind == WalletPostingKind.Transfer && p.FromOwnerId == w.Rider.Id));
        await w.Balanced();
    });

    [PostgresFact]
    public Task TwoPartialRefundsRacingNeverExceedTheCapturedFareAndOneKeyRequestsOnce() => A3World.Run(async w =>
    {
        await w.Fund(5000);
        var fare = await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, Yer(1000)));
        RefundRequest Ask(long rials) => new(fare.Id, Yer(rials), "wrong_amount", "original");
        // Two staff of the city ask for 600 of the 1,000 at the same moment: one is taken, the other refused.
        var race = await Task.WhenAll(w.Send(w.First, HttpMethod.Post, "refunds", Ask(600)), w.Send(w.Second, HttpMethod.Post, "refunds", Ask(600)));
        Assert.Single(race, r => r.IsSuccessStatusCode);
        Assert.Single(race, r => r.StatusCode == HttpStatusCode.Conflict);
        var winner = await w.Decode<Refund>(race.Single(r => r.IsSuccessStatusCode));
        // The same key sent again names the same request; with another amount it is refused.
        var key = A3World.NewKey();
        var small = await w.Post<Refund>(w.Third, "refunds", Ask(100), key: key);
        Assert.Equal(small.Id, (await w.Post<Refund>(w.Third, "refunds", Ask(100), key: key)).Id);
        await w.Refused(HttpStatusCode.Conflict, "idempotency_conflict", w.Send(w.Third, HttpMethod.Post, "refunds", Ask(200), key: key));
        await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.Third, HttpMethod.Post, "refunds", Ask(301)));
        await using (var db = w.Db())
            Assert.Equal((2, 700L), (await db.Set<Domain.Payments.RefundRequest>().CountAsync(r => r.PaymentId == fare.Id), await db.Set<Domain.Payments.RefundRequest>().Where(r => r.PaymentId == fare.Id).SumAsync(r => r.AmountMinor) / 100));
        await w.Balanced();
    });

    [PostgresFact]
    public Task RefundApprovedByTwoStaffAtOnceOnOneVersionCreditsTheRiderOnce() => A3World.Run(async w =>
    {
        await w.Fund(5000);
        var fare = await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, Yer(1000)));
        var refund = await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, Yer(400), "wrong_amount", "original"));
        var race = await Task.WhenAll(
            w.Send(w.Second, HttpMethod.Post, $"refunds/{refund.Id}/decision", new Decision("approve"), 1),
            w.Send(w.Third, HttpMethod.Post, $"refunds/{refund.Id}/decision", new Decision("approve"), 1));
        Assert.Single(race, r => r.IsSuccessStatusCode);
        Assert.All(race.Where(r => !r.IsSuccessStatusCode), r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.PreconditionFailed }));
        // The same decision with the same key is answered from the record and moves nothing more.
        var key = A3World.NewKey();
        var other = await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, Yer(100), "wrong_amount", "original"));
        var once = await w.Post<Refund>(w.Second, $"refunds/{other.Id}/decision", new Decision("approve"), 1, key);
        Assert.Equal((once.Id, once.Status), (await w.Post<Refund>(w.Second, $"refunds/{other.Id}/decision", new Decision("approve"), 1, key)) is var again ? (again.Id, again.Status) : default);
        Assert.Equal(4500, await w.Balance(w.Rider));
        Assert.Equal(Yer(500), (await w.Get<PaymentIntent>(w.Rider, $"payments/{fare.Id}")).Refunded);
        await using (var db = w.Db())
        {
            Assert.Equal(2, await db.Set<PaymentOperation>().CountAsync(p => p.ParentId == fare.Id && p.Kind == PaymentKind.Refund));
            Assert.Equal(2, await db.Set<WalletPosting>().CountAsync(p => p.Kind == WalletPostingKind.Refund && p.ToOwnerId == w.Rider.Id));
        }
        // What is left, and not a minor unit more.
        await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.First, HttpMethod.Post, "refunds", new RefundRequest(fare.Id, Yer(501), "wrong_amount", "original")));
        var rest = await w.Post<Refund>(w.First, "refunds", new RefundRequest(fare.Id, Yer(500), "wrong_amount", "original"));
        await w.Post<Refund>(w.Third, $"refunds/{rest.Id}/decision", new Decision("approve"), 1);
        await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.First, HttpMethod.Post, "refunds", new RefundRequest(fare.Id, Yer(1), "wrong_amount", "original")));
        Assert.Equal((5000, Yer(1000)), (await w.Balance(w.Rider), (await w.Get<PaymentIntent>(w.Rider, $"payments/{fare.Id}")).Refunded));
        await w.Balanced();
    });

    [PostgresFact]
    public Task WithdrawalSentFourTimesAtOnceWithOneKeyHoldsOnceAndTwoApprovalsAtOncePayOnce() => A3World.Run(async w =>
    {
        await w.Fund(5000);
        await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, Yer(1000)));
        var jawali = await w.Provider();
        var account = await w.Post<PayoutMethod>(w.Captain, "payout-methods", new PayoutMethodInput(jawali, "+967771234567"));
        var key = A3World.NewKey();
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => w.Send(w.Captain, HttpMethod.Post, "withdrawals", new WithdrawalRequest(Yer(500), account.Id), key: key)));
        var ids = new List<Guid>();
        foreach (var a in answers) ids.Add((await w.Decode<Withdrawal>(a)).Id);
        Assert.Single(ids.Distinct());
        await w.Refused(HttpStatusCode.Conflict, "idempotency_conflict", w.Send(w.Captain, HttpMethod.Post, "withdrawals", new WithdrawalRequest(Yer(600), account.Id), key: key));
        var held = await w.Get<Wallet>(w.Captain, "wallet");
        Assert.Equal((Yer(400), Yer(500)), (held.Available, held.Held));
        var race = await Task.WhenAll(
            w.Send(w.First, HttpMethod.Post, $"withdrawals/{ids[0]}/decision", new Decision("approve"), 1),
            w.Send(w.Second, HttpMethod.Post, $"withdrawals/{ids[0]}/decision", new Decision("approve"), 1));
        Assert.Single(race, r => r.IsSuccessStatusCode);
        Assert.All(race.Where(r => !r.IsSuccessStatusCode), r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.PreconditionFailed }));
        w.Clock.Now = w.Clock.Now.AddSeconds(4);
        await Task.WhenAll(w.Work(), w.Work(), w.Get<Withdrawal>(w.Captain, $"withdrawals/{ids[0]}"));
        Assert.Equal("succeeded", (await w.Get<Withdrawal>(w.Captain, $"withdrawals/{ids[0]}")).Status);
        var after = await w.Get<Wallet>(w.Captain, "wallet");
        Assert.Equal((Yer(400), Yer(0)), (after.Available, after.Held));
        await using (var db = w.Db())
        {
            Assert.Equal(1, await db.Set<PayoutRequest>().CountAsync(p => p.CaptainId == w.Captain.Id));
            Assert.Equal(1, await db.Set<WalletPosting>().CountAsync(p => p.Kind == WalletPostingKind.Hold && p.ReferenceId == ids[0]));
            Assert.Equal(1, await db.Set<WalletPosting>().CountAsync(p => p.Kind == WalletPostingKind.Payout && p.ReferenceId == ids[0]));
            Assert.Equal(0, await db.Set<WalletPosting>().CountAsync(p => p.Kind == WalletPostingKind.Release && p.ReferenceId == ids[0]));
        }
        await w.Balanced();
    });

    [PostgresFact]
    public Task WithdrawalRejectedAndApprovedAtOnceEitherReturnsOrPaysTheHeldMoneyNeverBoth() => A3World.Run(async w =>
    {
        await w.Fund(5000);
        await w.Post<PaymentIntent>(w.Rider, "payments", new PaymentRequest(w.Trips[0], PaymentSettlement.WalletProvider, Yer(1000)));
        var account = await w.Post<PayoutMethod>(w.Captain, "payout-methods", new PayoutMethodInput(await w.Provider(), "+967771234567"));
        var asked = await w.Post<Withdrawal>(w.Captain, "withdrawals", new WithdrawalRequest(Yer(700), account.Id));
        var race = await Task.WhenAll(
            w.Send(w.First, HttpMethod.Post, $"withdrawals/{asked.Id}/decision", new Decision("approve"), 1),
            w.Send(w.Second, HttpMethod.Post, $"withdrawals/{asked.Id}/decision", new Decision("reject", "needs_review"), 1));
        Assert.Single(race, r => r.IsSuccessStatusCode);
        w.Clock.Now = w.Clock.Now.AddSeconds(4); await w.Work();
        var final = await w.Get<Withdrawal>(w.Captain, $"withdrawals/{asked.Id}");
        var wallet = await w.Get<Wallet>(w.Captain, "wallet");
        if (race[0].IsSuccessStatusCode) Assert.Equal(("succeeded", Yer(200), Yer(0)), (final.Status, wallet.Available, wallet.Held));
        else Assert.Equal(("rejected", Yer(900), Yer(0)), (final.Status, wallet.Available, wallet.Held));
        await using (var db = w.Db())
            Assert.Equal(1, await db.Set<WalletPosting>().CountAsync(p => (p.Kind == WalletPostingKind.Payout || p.Kind == WalletPostingKind.Release) && p.ReferenceId == asked.Id));
        await w.Balanced();
    });

    [PostgresFact]
    public Task PromotionCreatedTwiceWithOneKeyExistsOnceAndAnotherBodyUnderThatKeyIsRefused() => A3World.Run(async w =>
    {
        var key = A3World.NewKey();
        var answers = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => w.Send(w.First, HttpMethod.Post, "promotions", w.Promotion("A3ONCE"), key: key)));
        var ids = new List<Guid>();
        foreach (var a in answers) ids.Add((await w.Decode<Promotion>(a)).Id);
        Assert.Single(ids.Distinct());
        await w.Refused(HttpStatusCode.Conflict, "idempotency_conflict", w.Send(w.First, HttpMethod.Post, "promotions", w.Promotion("A3OTHER"), key: key));
        var all = (await w.Get<PromotionPage>(w.First, "promotions")).Items;
        Assert.Single(all, p => p.Code == "A3ONCE"); Assert.DoesNotContain(all, p => p.Code == "A3OTHER");
    });

    [PostgresFact]
    public Task PromotionUpdatedByTwoStaffAtOnceOnOneVersionAppliesOnce() => A3World.Run(async w =>
    {
        var made = await w.Post<Promotion>(w.First, "promotions", w.Promotion("A3RACE"));
        var race = await Task.WhenAll(
            w.Send(w.First, HttpMethod.Put, $"promotions/{made.Id}", w.Promotion("A3RACE", title: "عرض أول"), made.Version),
            w.Send(w.Second, HttpMethod.Put, $"promotions/{made.Id}", w.Promotion("A3RACE", title: "عرض ثان"), made.Version));
        Assert.Single(race, r => r.IsSuccessStatusCode);
        Assert.All(race.Where(r => !r.IsSuccessStatusCode), r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.PreconditionFailed }));
        var winner = await w.Decode<Promotion>(race.Single(r => r.IsSuccessStatusCode));
        var stored = Assert.Single((await w.Get<PromotionPage>(w.First, "promotions")).Items, p => p.Id == made.Id);
        Assert.Equal((made.Version + 1, winner.Title), (stored.Version, stored.Title));
    });

    [PostgresFact]
    public Task CouponExpiredDisabledFirstTripOnlyOrUnknownIsRefusedAndTheFareStaysAsItWas() => A3World.Run(async w =>
    {
        async Task<(long?, long)> Fare() { await using var read = w.Db(); var t = await read.Set<TripLifecycle>().AsNoTracking().SingleAsync(t => t.Id == w.Trips[0]); return (t.FinalFareMinor, t.DiscountMinor); }
        var before = await Fare(); var shown = await w.Get<Trip>(w.Rider, $"trips/{w.Trips[0]}");
        var open = await w.Post<Promotion>(w.First, "promotions", w.Promotion("A3OPEN"));
        await w.Post<Promotion>(w.First, "promotions", w.Promotion("A3SHORT", validTo: w.Clock.Now.AddMinutes(2)));
        await w.Post<Promotion>(w.First, "promotions", w.Promotion("A3OFF", enabled: false));
        await w.Post<Promotion>(w.First, "promotions", w.Promotion("A3FIRST", eligibility: "firstTrip"));
        Assert.True((await w.Post<CouponResult>(w.Rider, "coupons/check", new CouponCheck("A3OPEN"))).Eligible);
        Assert.True((await w.Post<CouponResult>(w.Friend, "coupons/check", new CouponCheck("A3FIRST"))).Eligible);
        w.Clock.Now = w.Clock.Now.AddMinutes(3);
        async Task Denied(UserAccount who, string code, string reason)
        {
            var result = await w.Post<CouponResult>(who, "coupons/check", new CouponCheck(code));
            Assert.Equal((false, reason, (Money?)null), (result.Eligible, result.ReasonCode, result.Discount));
        }
        await Denied(w.Rider, "A3SHORT", "coupon_inactive");
        await Denied(w.Rider, "A3OFF", "coupon_inactive");
        await Denied(w.Rider, "A3FIRST", "coupon_ineligible");
        await Denied(w.Rider, "A3NONE", "coupon_not_found");
        await Denied(w.Rider, "a3open", "coupon_not_found");
        // Switching the open one off takes it away from the next check.
        var off = await w.Ok<Promotion>(w.Send(w.First, HttpMethod.Put, $"promotions/{open.Id}", w.Promotion("A3OPEN", enabled: false), open.Version));
        Assert.False(off.Enabled);
        await Denied(w.Rider, "A3OPEN", "coupon_inactive");
        Assert.Equal(before, await Fare());
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(shown), System.Text.Json.JsonSerializer.Serialize(await w.Get<Trip>(w.Rider, $"trips/{w.Trips[0]}")));
        await using var db = w.Db();
        Assert.Equal(0, await db.Set<Nuqla.Application.Promotions.CouponRedemption>().CountAsync());
    });
}

/// <summary>The host of AMoneyCoverageTests with payments and promotions on, three staff in the city (a refund needs
/// a second person), a rider with three completed trips of 1,000 rials, a second rider and their captain.</summary>
internal sealed class A3World
{
    public required TestClock Clock { get; init; }
    public required DbContextOptions<NuqlaDbContext> Options { get; init; }
    public required HttpClient Client { get; init; }
    public required WebApplication App { get; init; }
    public required WireValidator Wire { get; init; }
    public required Dictionary<Guid, string> Tokens { get; init; }
    public required UserAccount First { get; init; }
    public required UserAccount Second { get; init; }
    public required UserAccount Third { get; init; }
    public required UserAccount Rider { get; init; }
    public required UserAccount Friend { get; init; }
    public required UserAccount Captain { get; init; }
    public required List<Guid> Trips { get; init; }
    public NuqlaDbContext Db() => new(Options);
    public static string NewKey() => "a3-" + Guid.NewGuid().ToString("N");

    public async Task<HttpResponseMessage> Send(UserAccount who, HttpMethod method, string path, object? body = null, long? version = null, string? key = null)
    {
        using var request = new HttpRequestMessage(method, "/api/v1/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Tokens[who.Id]);
        if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", key ?? NewKey());
        if (version is { } v) request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        return await Client.SendAsync(request);
    }

    public async Task<T> Decode<T>(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
        return Wire.Decode<T>(text);
    }

    public async Task<T> Ok<T>(Task<HttpResponseMessage> pending) { using var response = await pending; return await Decode<T>(response); }
    public Task<T> Get<T>(UserAccount who, string path) => Ok<T>(Send(who, HttpMethod.Get, path));
    public Task<T> Post<T>(UserAccount who, string path, object body, long? version = null, string? key = null) => Ok<T>(Send(who, HttpMethod.Post, path, body, version, key));

    public async Task Refused(HttpStatusCode status, string code, Task<HttpResponseMessage> pending)
    {
        using var response = await pending; var text = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"{(int)response.StatusCode} {text}");
        Assert.Equal(code, JsonDocument.Parse(text).RootElement.GetProperty("code").GetString());
    }

    public async Task<long> Balance(UserAccount who) => (await Get<Wallet>(who, "wallet")).Available.MinorUnits / 100;
    public async Task<Guid> Provider() => (await Get<RiderPaymentProviderPage>(Rider, "payment-providers/available")).Items[0].Id;
    public async Task Work() { await using var scope = App.Services.CreateAsyncScope(); await scope.ServiceProvider.GetRequiredService<PaymentSettlement>().AdvanceAllAsync(default); }

    /// <summary>Tops the rider's wallet up through the trial provider and waits for its answer.</summary>
    public async Task Fund(long rials)
    {
        var quote = await Post<TopUpQuote>(Rider, "wallet/top-up-quotes", new TopUpQuoteRequest(new(rials * 100, "YER"), await Provider()));
        var top = await Post<PaymentIntent>(Rider, "wallet/top-ups", new TopUpRequest(quote.Id));
        Clock.Now = Clock.Now.AddSeconds(4);
        Assert.Equal("succeeded", (await Get<PaymentIntent>(Rider, $"payments/{top.Id}")).Status);
        Assert.Equal(rials, await Balance(Rider));
    }

    /// <summary>The wallet journal adds up: every bucket and every hold balances.</summary>
    public async Task Balanced()
    {
        await using var db = Db();
        Assert.True((await new WalletReconciliationService(db).ReconcileAsync(default)).Balanced);
    }

    public PromotionInput Promotion(string code, string title = "عرض تجريبي", DateTimeOffset? validTo = null, bool enabled = true, string eligibility = "all") =>
        new(code, title, Clock.Now.AddDays(-1), validTo ?? Clock.Now.AddDays(10), enabled, "percentage", eligibility, global::RouteRegistrationTests.TestCity, 1000);

    public static async Task Run(Func<A3World, Task> test)
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_cov_a3_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero) };
        var city = global::RouteRegistrationTests.TestCity;
        string[] all = OperationAuthorization.AllControlPermissions();
        UserAccount Control(string name)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + name, "control", clock.Now);
            account.UpdateProfile(name, name + "@example.test", null); account.SetPermissions(all);
            return account;
        }
        UserAccount Person(string role, string name) { var a = new UserAccount(Guid.NewGuid(), IdentityTestHost.Phone(), role, clock.Now); a.UpdateProfile(name, null, null); return a; }
        var owner = Control("owner"); var first = Control("first"); var second = Control("second"); var third = Control("third");
        var rider = Person("rider", "راكب تجريبي"); var friend = Person("rider", "راكب ثان"); var captain = Person("captain", "كابتن تجريبي");
        var settings = global::RouteRegistrationTests.QualificationSettings();
        global::RouteRegistrationTests.EnableDocuments(settings); global::RouteRegistrationTests.EnableJoining(settings); global::RouteRegistrationTests.EnablePayments(settings);
        settings["Promotions:Enabled"] = "true"; settings["Promotions:MaximumUsesPerRider"] = "1"; settings["Promotions:InviteUrl"] = "https://api.example.test/invite/";
        var zone = Guid.NewGuid(); var trips = new List<Guid>();
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
                db.AddRange(owner, first, second, third, rider, friend, captain);
                await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", all, clock.Now, default);
                await db.SaveChangesAsync();
                var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 2)).Id;
                foreach (var member in new[] { first, second, third })
                    db.Add(new StaffAssignment(member.Id, role, city, member.FullName + "@example.test", owner.Id, clock.Now));
                db.Add(new CaptainRegistrationRecord(captain.Id, city, clock.Now));
                await using (var work = await new EfUnitOfWork(db).BeginAsync("coverage-a3", default))
                {
                    new ZoneRepository(db).Add(new(zone, city, "حدة", [new(15.2, 44.1), new(15.2, 44.4), new(15.5, 44.4), new(15.5, 44.1)], true, 10_000, 1));
                    await work.CommitAsync(default);
                }
                var start = clock.Now.AddHours(-1);
                var tariff = new FareTariff(Guid.NewGuid(), zone, Guid.NewGuid(), 1, 100_000, 0, 0, 0, 0, 10_000, 1000, start, true);
                db.Add(tariff);
                for (var i = 0; i < 3; i++)
                {
                    var at = start.AddMinutes(i * 10); var id = Guid.NewGuid();
                    var quote = FareCalculator.Issue(rider.Id, Guid.NewGuid(), Guid.NewGuid(), zone, tariff.CategoryId, 4, 1500, 90, false, tariff, at, TimeSpan.FromMinutes(5));
                    quote.BindRouteEvidence(new(zone, 1, 10_000, zone, 1, 10_000, 1, 15.35, 44.2, 15.4, 44.3, at));
                    db.Add(new FareQuotePresentation(quote, new(new(quote.PickupId, "Pickup", "Pickup", 15.35, 44.2), new(quote.DestinationId, "Destination", "Destination", 15.4, 44.3), "اقتصادي", 35, 60)));
                    quote.MarkConsumed(id, at.AddSeconds(1));
                    var trip = TripLifecycle.CreateSearching(id, rider.Id, InitialCashPolicy.MethodId, quote);
                    trip.Assign(1, captain.Id, Guid.NewGuid(), at.AddSeconds(2)); trip.MarkArrived(2, captain.Id, at.AddSeconds(3)); trip.MarkStarted(3, captain.Id, at.AddSeconds(4));
                    trip.MarkCompleted(4, captain.Id, new(id, 4, Guid.NewGuid(), Guid.NewGuid(), 2500, 60, false, at.AddSeconds(94)), tariff, at.AddSeconds(94));
                    db.AddRange(quote, trip); trips.Add(id);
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
            var world = new A3World
            {
                Clock = clock, Options = options.Options, Client = client, App = app, Wire = WireValidator.FromEmbeddedContract(), Tokens = tokens,
                First = first, Second = second, Third = third, Rider = rider, Friend = friend, Captain = captain, Trips = trips,
            };
            // Tips are given explicitly here, never from a saved percentage.
            await world.Ok<Preferences>(world.Send(rider, HttpMethod.Put, "me/preferences", new Preferences("ar", true, false, 0)));
            await test(world);
            await app.StopAsync();
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var db = Context(); await db.Database.EnsureDeletedAsync(); }
    }
}
