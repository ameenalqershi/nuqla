using System.Net;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Finance;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Finance;

/// <summary>Application servers do not share one clock. A trip paid in cash belongs to exactly one settlement
/// whatever each server believes the time is, and a total that misses a trip is never shown as final.</summary>
public sealed class SettlementCompletenessTests
{
    private static readonly CashSettlementPolicy Policy = new(Guid.NewGuid(), 1, 100);

    private static async Task<Settlement> Prepare(A3World w, DateTimeOffset from, DateTimeOffset to)
    {
        await using var db = w.Db();
        return await new CashSettlementDraftService(db, w.Clock, Policy).PrepareAsync(w.Captain.Id, from, to, default);
    }

    private static Task<HttpResponseMessage> Confirm(A3World w, int index, string? key = null) =>
        w.Send(w.Captain, HttpMethod.Post, $"trips/{w.Trips[index]}/cash-confirmation", version: 5, key: key);

    /// <summary>The first trip is paid and settled; the clock then stands after the settled period.</summary>
    private static async Task<(DateTimeOffset From, DateTimeOffset To, Settlement Draft)> Settled(A3World w)
    {
        var from = w.Clock.Now; var to = from.AddSeconds(10);
        w.Clock.Now = from.AddSeconds(1);
        await w.Ok<TripCashConfirmation>(Confirm(w, 0));
        w.Clock.Now = to.AddSeconds(10);
        return (from, to, await Prepare(w, from, to));
    }

    [PostgresFact]
    public Task ConfirmationFromALateServerIsKeptOutOfASettledPeriodAndCollectedByTheNext() => A3World.Run(async w =>
    {
        var (from, to, draft) = await Settled(w);
        var key = A3World.NewKey();
        foreach (var late in new[] { from, to.AddTicks(-10) })
        {
            w.Clock.Now = late;
            await w.Refused(HttpStatusCode.Conflict, "state_conflict", Confirm(w, 1, key));
        }
        await using (var db = w.Db())
            Assert.Null((await db.Set<TripLifecycle>().SingleAsync(t => t.Id == w.Trips[1])).CashConfirmedAt);
        // The same request succeeds once the clock has caught up, and the next settlement holds the trip.
        w.Clock.Now = to;
        var receipt = await w.Ok<TripCashConfirmation>(Confirm(w, 1, key));
        Assert.Equal(to, receipt.ConfirmedAt);
        w.Clock.Now = to.AddSeconds(20);
        var next = await Prepare(w, to, to.AddSeconds(10));
        await using (var db = w.Db())
        {
            var lines = await db.Set<CashSettlementLine>().ToDictionaryAsync(l => l.TripId, l => l.SettlementId);
            Assert.Equal(new Dictionary<Guid, Guid> { [w.Trips[0]] = draft.Id, [w.Trips[1]] = next.Id }, lines);
        }
        Assert.Equal(2, (await w.Get<SettlementPage>(w.Captain, "settlements")).Items.Count);
        await w.Balanced();
    });

    [PostgresFact]
    public Task SettlementThatMissesATripIsNeverShownToTheCaptainOrApproved() => A3World.Run(async w =>
    {
        var (from, to, draft) = await Settled(w);
        // Data written before late confirmations were refused.
        await using (var db = w.Db())
        {
            var trip = await db.Set<TripLifecycle>().SingleAsync(t => t.Id == w.Trips[1]);
            trip.ConfirmCash(5, w.Captain.Id, new string('a', 64), from.AddSeconds(2));
            await db.SaveChangesAsync();
        }
        var fault = await Assert.ThrowsAsync<AppFault>(() => Prepare(w, from, to));
        Assert.Equal((409, "state_conflict"), (fault.Status, fault.Code));
        await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.Captain, HttpMethod.Get, $"settlements/{draft.Id}"));
        await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.Captain, HttpMethod.Get, "settlements"));
        // Staff keep their list, but this settlement cannot be opened as if it were right.
        Assert.Equal(draft.Id, Assert.Single((await w.Get<SettlementPage>(w.First, "settlements")).Items).Id);
        await w.Refused(HttpStatusCode.Conflict, "state_conflict", w.Send(w.First, HttpMethod.Get, $"settlements/{draft.Id}"));
    });
}
