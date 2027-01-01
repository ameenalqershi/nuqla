using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Pricing;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Regression.Round14;

/// <summary>Every sensitive change waits in the same record. Whatever its kind, a server clock that went back neither
/// shows it before it was made nor lets a later proposal be dated before the one it replaces.</summary>
public sealed class ProposalClockTests
{
    private static Money Yer(long rials) => new(rials * 100, "YER");

    [PostgresTheory]
    [InlineData("price")]
    [InlineData("category")]
    [InlineData("zone")]
    public Task AProposalKeepsItsPlaceInTimeWhenTheClockGoesBack(string kind) => A4World.Run(async w =>
    {
        var zone = await w.ZoneOf(0); Guid id; Func<int, object> body; string ask; Func<IServiceProvider, AuthenticatedActor, Task<object>> list;
        if (kind == "price")
        {
            await using var db = w.Db();
            id = await db.Set<FareTariff>().Where(t => t.ZoneId == zone.Id).Select(t => t.Id).SingleAsync();
            var starts = w.Clock.Now.AddDays(1);
            body = n => new PricingRuleInput(Yer(900 + n), Yer(0), Yer(0), Yer(0), Yer(0), 10_000, 1000, starts, true);
            var rule = new PricingRule(id, zone.Id, Guid.NewGuid(), Yer(1000), Yer(0), Yer(0), Yer(0), 1000, true, 1, Yer(0), 10_000, w.Clock.Now);
            (ask, list) = ($"pricing-rules/{id}/approval-requests", async (app, who) => await app.GetRequiredService<PricingApprovalService>().DescribeAsync(who, new([rule]), default));
        }
        else if (kind == "category")
        {
            var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
            await w.StoreAsync(category); id = category.Id;
            body = n => new VehicleCategoryInput("Comfort " + n, 4, true);
            (ask, list) = ($"vehicle-categories/{id}/approval-requests", async (app, who) => await app.GetRequiredService<CategoryApprovalService>().DescribeAsync(who, new([new(id, "Economy", 4, true, 1)]), default));
        }
        else
        {
            id = zone.Id;
            body = n => new ZoneChangeRequest(ZoneTools.Input(zone) with { Name = "Renamed " + n }, zone.Id, zone.Version);
            (ask, list) = (ZoneTools.Requests, async (app, who) => await app.GetRequiredService<ZoneApprovalService>().ListAsync(who, null, 100, default));
        }
        async Task<Guid> Propose(int n)
        {
            var answer = await w.Ask(w.Near1, HttpMethod.Post, ask, body(n), 1);
            ZoneTools.Is(answer, 200);
            return w.Wire.Decode<Approval>(answer.Body).Id;
        }
        async Task<string> Listed()
        {
            await using var db = w.Db(); await using var scope = w.App.Services.CreateAsyncScope();
            var session = await db.Set<LoginSession>().Where(s => s.ActorId == w.Near2.Id).Select(s => s.Id).SingleAsync();
            return JsonSerializer.Serialize(await list(scope.ServiceProvider, new(w.Near2.Id, session, "control", OperationAuthorization.AllControlPermissions())));
        }
        async Task<ChangeProposal> Stored() { await using var db = w.Db(); return await db.Set<ChangeProposal>().AsNoTracking().SingleAsync(p => p.ResourceId == id); }

        var made = w.Clock.Now = w.Clock.Now.AddMinutes(10);
        var first = await Propose(1);
        A4World.Sees(await Listed(), [first], [], "waiting");
        w.Clock.Now = made.AddMinutes(-5);
        A4World.Sees(await Listed(), [], [first], "before it was made");
        var second = await Propose(2);
        Assert.Equal((second, made), ((await Stored()).ProposalId, (await Stored()).CreatedAt));
        Assert.True((await Stored()).ExpiresAt > made);
        w.Clock.Now = made;
        A4World.Sees(await Listed(), [second], [first], "caught up");
    });
}
