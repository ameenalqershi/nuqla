using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Administration;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Regression.Round14;

/// <summary>A request repeated with its key gives the first answer again, and only to somebody who may still have it.
/// One member of staff of the near city does each thing once, is moved to the far city, repeats it, and comes back.</summary>
public sealed class ReplayAuthorityTests
{
    private sealed record Request(UserAccount Who, string Path, object Body, long? Version = null);
    private static Money Yer(long rials) => new(rials * 100, "YER");

    private static async Task<long> VersionOf(A4World w, string path) => Round14Tools.VersionIn(await w.Text(w.Near1, path));

    private static async Task<Request> Prepare(A4World w, string operation)
    {
        var near = w.Cities[0];
        switch (operation)
        {
            case "createRefund": return new(w.Near1, "refunds", new RefundRequest(near.Fare, Yer(100), "wrong_amount", "original"));
            case "decideRefund": return new(w.Near2, $"refunds/{near.Refund}/decision", new Decision("approve"), 1);
            case "decideWithdrawal": return new(w.Near1, $"withdrawals/{near.Withdrawal}/decision", new Decision("approve"), 1);
            case "decideReconciliation": return new(w.Near1, $"reconciliations/{near.TopUp}/decision", new Decision("approve"), await VersionOf(w, $"reconciliations/{near.TopUp}"));
            case "changeRiderAccount": return new(w.Near1, $"riders/{near.Rider.Id}/account-actions", new AccountAction("suspend", "misconduct"), await VersionOf(w, $"riders/{near.Rider.Id}"));
            case "changeCaptainAccount": return new(w.Near1, $"captains/{near.Captain.Id}/account-actions", new AccountAction("suspend", "misconduct"), await VersionOf(w, $"captains/{near.Captain.Id}"));
            case "requestPricingApproval":
                await using (var db = w.Db())
                {
                    var tariff = await db.Set<FareTariff>().AsNoTracking().SingleAsync(t => t.BaseFare == 100_000);
                    return new(w.Near1, $"pricing-rules/{tariff.Id}/approval-requests", new PricingRuleInput(Yer(900), Yer(0), Yer(0), Yer(0), Yer(0), 10_000, 1000, w.Clock.Now.AddDays(1), true), 1);
                }
            case "requestZoneApproval": return new(w.Near1, ZoneTools.Requests, new ZoneChangeRequest(ZoneTools.Area(near.Id, "North", 16.0)));
            case "requestCategoryApproval":
                var category = new FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
                await w.StoreAsync(category);
                return new(w.Near1, $"vehicle-categories/{category.Id}/approval-requests", new VehicleCategoryInput("Comfort", 4, true), 1);
            case "createPromotion":
                return new(w.Near1, "promotions", new PromotionInput("NEARONLY", "Near offer", w.Clock.Now, w.Clock.Now.AddDays(9), true, "percentage", "all", near.Id, DiscountBasisPoints: 1000));
            case "createStaff":
                w.App.Configuration["Identity:OtpHashKey"] = new string('k', 40);
                await using (var db = w.Db())
                    return new(w.Near1, "staff", new StaffInput("New person", "new.person@example.test", await db.Set<StaffAssignment>().Where(a => a.ActorId == w.Near2.Id).Select(a => a.RoleId).SingleAsync(), near.Id));
            case "decideFraudReview":
                var review = new RiskReview("duplicate_payment", near.Fare, near.Rider.Id, "rider", 100_000, "Two payments in one minute", w.Clock.Now);
                await w.StoreAsync(review);
                return new(w.Near1, $"fraud-reviews/{review.Id}/decision", new Decision("approve"), 1);
            case "assignIncident" or "resolveIncident":
                var (status, body) = await w.Ask(near.Rider, HttpMethod.Post, "incidents", new IncidentInput("other", "The near rider asked for help", near.Trips[0]));
                Assert.True(status == 200, body);
                var id = JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid();
                return operation == "assignIncident" ? new(w.Near1, $"incidents/{id}/assignment", new IncidentAssignment(w.Near2.Id), 1)
                    : new(w.Near1, $"incidents/{id}/decision", new IncidentDecision("resolve", "handled", Notes: "Spoke with both"), 1);
            default: throw new ArgumentOutOfRangeException(nameof(operation));
        }
    }

    [PostgresTheory]
    [InlineData("createRefund")]
    [InlineData("decideRefund")]
    [InlineData("decideWithdrawal")]
    [InlineData("decideReconciliation")]
    [InlineData("changeRiderAccount")]
    [InlineData("changeCaptainAccount")]
    [InlineData("requestPricingApproval")]
    [InlineData("requestZoneApproval")]
    [InlineData("requestCategoryApproval")]
    [InlineData("createPromotion")]
    [InlineData("createStaff")]
    [InlineData("decideFraudReview")]
    [InlineData("assignIncident")]
    [InlineData("resolveIncident")]
    public Task ARepeatIsAnsweredOnlyWhileTheResourceIsStillInReach(string operation) => A4World.Run(async w =>
    {
        var (request, key) = (await Prepare(w, operation), Round14Tools.NewKey());
        Task<(int Status, string Body)> Send() => w.Ask(request.Who, HttpMethod.Post, request.Path, request.Body, request.Version, key);
        var first = await Send();
        Assert.True(first.Status is 200 or 201, Round14Tools.Masked($"{first.Status} {first.Body}"));
        Assert.Equal(first, await Send());
        var (audits, rows) = await Written(w);

        await using (var db = w.Db()) // Every city serves every category, so only losing the job itself ends that reach.
            if (operation == "requestCategoryApproval") await db.Set<StaffAssignment>().Where(a => a.ActorId == request.Who.Id).ExecuteDeleteAsync();
            else await w.Db().MoveStaffAsync(request.Who.Id, w.Cities[1].Id);
        var refused = await Send();
        Assert.True(refused.Status is 403 or 404, Round14Tools.Masked($"expected 403 or 404, got {refused.Status} {refused.Body}"));
        Assert.Contains(refused.Status == 403 ? "forbidden" : "not_found", refused.Body);
        Assert.Equal((audits, rows), await Written(w));
        if (operation == "requestCategoryApproval") return;

        // Back in the city, the same key still answers and still does nothing twice.
        await w.Db().MoveStaffAsync(request.Who.Id, w.Cities[0].Id);
        Assert.Equal(first.Status, (await Send()).Status);
        Assert.Equal((audits, rows), await Written(w));
        // Different data under the same key is a conflict and never an answer.
        var other = await w.Ask(request.Who, HttpMethod.Post, request.Path, request.Body, (request.Version ?? 1) + 1, key);
        Assert.True(request.Version is null ? other.Status == first.Status : other.Status == 409 && other.Body.Contains("idempotency_conflict", StringComparison.Ordinal), other.Status.ToString());
        await w.Balanced();
    });

    /// <summary>The move and the repeat at once: the repeat is stopped on its key, the person moves, the repeat goes on.</summary>
    [PostgresFact]
    public Task ARepeatThatWaitsWhileThePersonMovesIsRefused() => A4World.Run(async w =>
    {
        var (request, key) = (await Prepare(w, "changeRiderAccount"), Round14Tools.NewKey());
        Task<(int Status, string Body)> Send() => w.Ask(request.Who, HttpMethod.Post, request.Path, request.Body, request.Version, key);
        Assert.Equal(200, (await Send()).Status);
        await using var barrier = await Barrier.HoldAsync(w.Db(), $"idempotency:{request.Who.Id}:changeRiderAccount:{key}");
        var repeat = Send();
        await barrier.ReachedByAsync(repeat);
        await w.Db().MoveStaffAsync(request.Who.Id, w.Cities[1].Id);
        await barrier.ReleaseAsync();
        Assert.InRange((await repeat).Status, 403, 404);
    });

    /// <summary>Who lost the permission itself is refused before anything is looked up.</summary>
    [PostgresTheory]
    [InlineData("createRefund", "pay-02.createRefund")]
    [InlineData("changeRiderAccount", "id-02.changeRiderAccount")]
    [InlineData("decideWithdrawal", "fin-01.decideWithdrawal")]
    public Task ARepeatWithoutThePermissionIsRefused(string operation, string permission) => A4World.Run(async w =>
    {
        var (request, key) = (await Prepare(w, operation), Round14Tools.NewKey());
        Task<(int Status, string Body)> Send() => w.Ask(request.Who, HttpMethod.Post, request.Path, request.Body, request.Version, key);
        Assert.Equal(200, (await Send()).Status);
        await w.Db().ChangeAsync<UserAccount>(a => a.Id == request.Who.Id, a => a.SetPermissions(a.Permissions.Except([permission]).ToArray()));
        Assert.Equal(403, (await Send()).Status);
    });

    /// <summary>A rider's own repeat never depends on a city.</summary>
    [PostgresFact]
    public Task ARidersOwnRepeatIsStillAnswered() => A4World.Run(async w =>
    {
        var (rider, key) = (w.Cities[0].Rider, Round14Tools.NewKey());
        var body = new IncidentInput("other", "I need somebody to call me", w.Cities[0].Trips[0]);
        var first = await w.Ask(rider, HttpMethod.Post, "incidents", body, key: key);
        Assert.Equal(200, first.Status);
        Assert.Equal(first, await w.Ask(rider, HttpMethod.Post, "incidents", body, key: key));
        Assert.Equal(404, (await w.Ask(w.Cities[1].Rider, HttpMethod.Post, "incidents", body, key: key)).Status);
    });

    private static async Task<(int Audits, int Keys)> Written(A4World w)
    {
        await using var db = w.Db();
        return (await db.Set<AuditEntry>().CountAsync(), await db.IdempotencyRecords.CountAsync());
    }
}
