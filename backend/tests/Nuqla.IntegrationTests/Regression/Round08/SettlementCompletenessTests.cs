using System.Net;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Finance;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Regression.Round08;

public sealed class SettlementCompletenessTests
{
    private static CashSettlementPolicy Policy() => new(Guid.NewGuid(), 1, 100);

    private static async Task Confirm(A3World w, int index, DateTimeOffset at)
    {
        w.Clock.Now = at;
        using var response = await w.Send(w.Captain, HttpMethod.Post, $"trips/{w.Trips[index]}/cash-confirmation", version: 5);
        var receipt = await w.Decode<TripCashConfirmation>(response);
        Assert.Equal(w.Trips[index], receipt.TripId);
    }

    private static async Task<Settlement> Prepare(A3World w, CashSettlementPolicy policy, DateTimeOffset from, DateTimeOffset to)
    {
        await using var db = w.Db();
        return await new CashSettlementDraftService(db, w.Clock, policy).PrepareAsync(w.Captain.Id, from, to, default);
    }

    private static async Task<(DateTimeOffset From, DateTimeOffset To, CashSettlementPolicy Policy, Settlement Draft)> Initial(A3World w)
    {
        var from = w.Clock.Now;
        var to = from.AddSeconds(10);
        await Confirm(w, 0, from.AddSeconds(1));
        w.Clock.Now = to.AddSeconds(10);
        var policy = Policy();
        var draft = await Prepare(w, policy, from, to);
        return (from, to, policy, draft);
    }

    // Model a trusted clock moving backwards (e.g. a lagging application node).
    // No database guards are disabled and the actual cash-confirmation endpoint is used.
    // Either the late confirmation must be refused or a later read/replay must fail closed.
    private static async Task<bool> TryLateConfirmation(A3World w, DateTimeOffset from, DateTimeOffset to)
    {
        w.Clock.Now = from.AddSeconds(2);
        using var response = await w.Send(w.Captain, HttpMethod.Post, $"trips/{w.Trips[1]}/cash-confirmation", version: 5);
        var accepted = response.IsSuccessStatusCode;
        if (!accepted)
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        w.Clock.Now = to.AddSeconds(20);
        await using var db = w.Db();
        Assert.Equal(accepted, await db.Set<TripLifecycle>().AnyAsync(t => t.Id == w.Trips[1] && t.CashConfirmedAt != null));
        return accepted;
    }

    [PostgresFact]
    public Task SettlementReplayCannotSilentlyOmitALateConfirmedTrip() => A3World.Run(async w =>
    {
        var initial = await Initial(w);
        if (!await TryLateConfirmation(w, initial.From, initial.To)) return;
        var fault = await Assert.ThrowsAsync<AppFault>(() => Prepare(w, initial.Policy, initial.From, initial.To));
        Assert.Equal(409, fault.Status);
    });

    [PostgresFact]
    public Task CaptainSettlementReadCannotSilentlyPresentIncompleteTotals() => A3World.Run(async w =>
    {
        var initial = await Initial(w);
        if (!await TryLateConfirmation(w, initial.From, initial.To)) return;
        using var response = await w.Send(w.Captain, HttpMethod.Get, $"settlements/{initial.Draft.Id}");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    });

    [PostgresFact]
    public Task IdenticalCompleteSettlementReplayDoesNotCreateAnotherDraft() => A3World.Run(async w =>
    {
        var initial = await Initial(w);
        var replay = await Prepare(w, initial.Policy, initial.From, initial.To);
        Assert.Equal(initial.Draft.Id, replay.Id);
        await using var db = w.Db();
        Assert.Single(await db.Set<CashSettlementDraft>().ToListAsync());
        Assert.Single(await db.Set<CashSettlementLine>().ToListAsync());
    });

    [PostgresFact]
    public Task AdjacentSettlementsAssignExactBoundaryTripOnlyToSecondPeriod() => A3World.Run(async w =>
    {
        var initial = await Initial(w);
        await Confirm(w, 1, initial.To);
        w.Clock.Now = initial.To.AddSeconds(20);
        var second = await Prepare(w, initial.Policy, initial.To, initial.To.AddSeconds(10));
        Assert.NotEqual(initial.Draft.Id, second.Id);
        await using var db = w.Db();
        var lines = await db.Set<CashSettlementLine>().ToListAsync();
        Assert.Equal(2, lines.Count);
        Assert.Equal(initial.Draft.Id, lines.Single(x => x.TripId == w.Trips[0]).SettlementId);
        Assert.Equal(second.Id, lines.Single(x => x.TripId == w.Trips[1]).SettlementId);
    });

    [PostgresFact]
    public Task OverlappingSettlementIsRejectedWithoutChangingFinancialRows() => A3World.Run(async w =>
    {
        var initial = await Initial(w);
        var fault = await Assert.ThrowsAsync<AppFault>(() =>
            Prepare(w, initial.Policy, initial.From.AddSeconds(1), initial.To.AddSeconds(1)));
        Assert.Equal(409, fault.Status);
        await using var db = w.Db();
        Assert.Single(await db.Set<CashSettlementDraft>().ToListAsync());
        Assert.Single(await db.Set<CashSettlementLine>().ToListAsync());
        await w.Balanced();
    });

    [PostgresFact]
    public Task DraftPreparationDoesNotMoveWalletMoneyOrRecordRemittance() => A3World.Run(async w =>
    {
        var rider = await w.Balance(w.Rider);
        var captain = await w.Balance(w.Captain);
        var initial = await Initial(w);
        Assert.Equal(rider, await w.Balance(w.Rider));
        Assert.Equal(captain, await w.Balance(w.Captain));
        await using var db = w.Db();
        Assert.Empty(await db.Set<CashRemittance>().ToListAsync());
        Assert.Empty(await db.Set<CashSettlementApprovalDecision>().ToListAsync());
        Assert.Equal(initial.Draft.Id, (await db.Set<CashSettlementDraft>().SingleAsync()).Id);
        await w.Balanced();
    });
}
