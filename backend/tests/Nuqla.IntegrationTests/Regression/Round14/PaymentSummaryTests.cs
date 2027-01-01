using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Regression.Round14;

/// <summary>The payments of the day in Yemen: nothing that has not happened yet, nothing of tomorrow, and one moment of
/// the database for the whole answer. The near city has a top-up of 5,000, a fare of 1,000, cash of 1,000 and a refund
/// that waits.</summary>
public sealed class PaymentSummaryTests
{
    private static (long Providers, long Cash, int Failed, int Refunds) Of(PaymentOperationsSummary s) =>
        (s.Providers.SkipLast(1).Sum(p => p.Amount.MinorUnits) / 100, s.Providers[^1].Amount.MinorUnits / 100, s.FailedCount, s.RefundCount);

    private static async Task<(long Providers, long Cash, int Failed, int Refunds)> Today(A4World w) => Of(await w.Get<PaymentOperationsSummary>(w.Near1, "payments/summary"));

    /// <summary>Puts one of the near city's records at this instant. Its own history has its own tests.</summary>
    private static async Task MoveAsync(A4World w, string what, DateTimeOffset at, bool failed = false)
    {
        var near = w.Cities[0];
        await using var db = w.Db();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica");
        Assert.Equal(1, what switch
        {
            "topUp" => await db.Set<TopUp>().Where(t => t.Id == near.TopUp).ExecuteUpdateAsync(t => t.SetProperty(x => x.UpdatedAt, at).SetProperty(x => x.Status, failed ? TopUpStatus.Failed : TopUpStatus.Succeeded).SetProperty(x => x.FailureCode, failed ? "declined" : null)),
            "fare" => await db.Set<PaymentOperation>().Where(p => p.Id == near.Fare).ExecuteUpdateAsync(p => p.SetProperty(x => x.UpdatedAt, at).SetProperty(x => x.Status, failed ? PaymentStatus.Failed : PaymentStatus.Succeeded)),
            _ => await db.Set<TripLifecycle>().Where(t => t.Id == near.Trips[0]).ExecuteUpdateAsync(t => t.SetProperty(x => x.CashConfirmedAt, at).SetProperty(x => x.UpdatedAt, at)),
        });
        await tx.CommitAsync();
    }

    private static async Task SignedInAsync(A4World w)
    {
        await using var db = w.Db();
        await db.Set<LoginSession>().ExecuteUpdateAsync(s => s.SetProperty(x => x.AccessExpiresAt, w.Clock.Now.AddDays(2)).SetProperty(x => x.RefreshExpiresAt, w.Clock.Now.AddDays(3)));
    }

    /// <summary>A record written while the server clock was ahead is not money of today until that moment comes.</summary>
    [PostgresTheory]
    [InlineData("topUp", 1000, 1000)]
    [InlineData("fare", 5000, 1000)]
    [InlineData("cash", 6000, 0)]
    public Task MoneyOfALaterMomentIsNotCountedYet(string what, long providers, long cash) => A4World.Run(async w =>
    {
        Assert.Equal((6000, 1000, 0, 1), await Today(w));
        await MoveAsync(w, what, w.Clock.Now.AddMicroseconds(1));
        Assert.Equal((providers, cash, 0, 1), await Today(w));
        w.Clock.Now = w.Clock.Now.AddMicroseconds(1);
        Assert.Equal((6000, 1000, 0, 1), await Today(w));
    });

    [PostgresTheory]
    [InlineData("topUp", 1000)]
    [InlineData("fare", 5000)]
    public Task AFailureOfALaterMomentIsNotCountedYet(string what, long providers) => A4World.Run(async w =>
    {
        await MoveAsync(w, what, w.Clock.Now.AddMinutes(5), failed: true);
        Assert.Equal((providers, 1000, 0, 1), await Today(w));
        w.Clock.Now = w.Clock.Now.AddMinutes(5);
        Assert.Equal((providers, 1000, 1, 1), await Today(w));
    });

    /// <summary>The day of Yemen ends at 21:00 UTC. What is stored at or after it belongs to the next day alone.</summary>
    [PostgresFact]
    public Task TomorrowsMoneyIsCountedTomorrowOnly() => A4World.Run(async w =>
    {
        var midnight = new DateTimeOffset(2026, 12, 17, 21, 0, 0, TimeSpan.Zero);
        await SignedInAsync(w);
        await MoveAsync(w, "topUp", midnight); await MoveAsync(w, "fare", midnight, failed: true); await MoveAsync(w, "cash", midnight.AddMicroseconds(-1));
        w.Clock.Now = midnight.AddMicroseconds(-1);
        Assert.Equal((0, 1000, 0, 1), await Today(w));
        w.Clock.Now = midnight;
        Assert.Equal((5000, 0, 1, 1), await Today(w));
        w.Clock.Now = midnight.AddDays(1).AddMicroseconds(-1);
        Assert.Equal((5000, 0, 1, 1), await Today(w));
        w.Clock.Now = midnight.AddDays(1);
        Assert.Equal((0, 0, 0, 1), await Today(w));
    });

    /// <summary>A server clock that went back two minutes sees the day as it was two minutes ago.</summary>
    [PostgresFact]
    public Task AClockThatWentBackShowsOnlyWhatHadHappenedByThen() => A4World.Run(async w =>
    {
        w.Clock.Now = new(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);
        await SignedInAsync(w);
        await MoveAsync(w, "topUp", w.Clock.Now.AddMinutes(-3)); await MoveAsync(w, "fare", w.Clock.Now); await MoveAsync(w, "cash", w.Clock.Now);
        Assert.Equal((6000, 1000, 0, 1), await Today(w));
        w.Clock.Now = w.Clock.Now.AddMinutes(-2);
        Assert.Equal((5000, 0, 0, 1), await Today(w));
    });

    /// <summary>Runs something once, right after the given query of the answer.</summary>
    private sealed class After(int query, Func<Task> run) : DbCommandInterceptor
    {
        private int seen;
        public bool Ran { get; private set; }
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData data, DbDataReader result, CancellationToken ct = default)
        {
            if (++seen == query) { Ran = true; await run(); }
            return result;
        }
    }

    /// <summary>Money moves between the queries of one answer: a top-up arrives, a captain confirms cash, and a waiting
    /// refund is decided. The answer is the day before all three or after all three, never a mixture.</summary>
    [PostgresTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public Task AnAnswerNeverMixesTwoMoments(int query) => A4World.Run(async w =>
    {
        var near = w.Cities[0];
        var provider = (await w.Get<RiderPaymentProviderPage>(near.Rider, "payment-providers/available")).Items[0].Id;
        var quote = await w.Post<TopUpQuote>(near.Rider, "wallet/top-up-quotes", new TopUpQuoteRequest(new(300_000, "YER"), provider));
        var topUp = await w.Post<PaymentIntent>(near.Rider, "wallet/top-ups", new TopUpRequest(quote.Id));
        w.Clock.Now = w.Clock.Now.AddSeconds(4);
        var before = await Today(w);
        Assert.Equal((6000, 1000, 0, 1), before);
        var change = new After(query, async () =>
        {
            Assert.Equal("succeeded", (await w.Get<PaymentIntent>(near.Rider, $"payments/{topUp.Id}")).Status);
            await w.Ok<TripCashConfirmation>(w.Send(near.Captain, HttpMethod.Post, $"trips/{near.Trips[2]}/cash-confirmation", version: 5));
            await w.Post<Refund>(w.Near2, $"refunds/{near.Refund}/decision", new Decision("reject", "not_justified"), 1);
        });
        var builder = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(builder, w.Db().Database.GetConnectionString()!);
        builder.AddInterceptors(change);
        await using var scope = w.App.Services.CreateAsyncScope();
        await using var db = new NuqlaDbContext(builder.Options);
        var service = new PaymentOperationsService(db, null!, null!, scope.ServiceProvider.GetRequiredService<PaymentSettlement>(), null!, w.Clock);
        var answer = Of(await service.SummaryAsync(new AuthenticatedActor(w.Near1.Id, Guid.NewGuid(), "control", ["pay-02.getPaymentOperationsSummary"]), default));
        Assert.True(change.Ran, "The answer needs fewer queries than this.");
        var after = await Today(w);
        Assert.Equal((9000, 2000, 0, 0), after);
        Assert.True(answer == before || answer == after, $"mixed answer {answer}");
        await w.Balanced();
    });
}
