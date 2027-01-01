using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Support;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Regression.Round05;

public sealed class OperationBoundaryTests
{
    [PostgresFact]
    public async Task ExpenseWithEmbeddedNulMustReturnClientErrorAndRollback()
    {
        await using var h = await CHost.StartAsync("r5expense");
        var before = await h.Snapshot();
        var result = await h.Send(HttpMethod.Post, "/expenses", "captain", new
        {
            amount = new { minorUnits = 100, currency = "YER" },
            category = "fuel", incurredAt = h.Clock.Now.AddMinutes(-1), notes = "fuel\0note"
        });
        var after = await h.Snapshot();
        Assert.Equal(before.OrderBy(x => x.Key).ToArray(), after.OrderBy(x => x.Key).ToArray());
        Assert.True(result.Status is 400 or 422, $"Expected client validation error, got {result.Status}: {result.Text}");
        await h.Ok(HttpMethod.Post, "/expenses", "captain", new
        {
            amount = new { minorUnits = 100, currency = "YER" },
            category = "fuel", incurredAt = h.Clock.Now.AddMinutes(-1), notes = "fuel note"
        });
        await using var db = h.Context();
        Assert.Single(await db.Set<CaptainExpense>().ToListAsync());
    }

    [PostgresFact]
    public async Task NoticeTitleWithEmbeddedNulMustReturnClientErrorAndRollback()
    {
        await using var h = await CHost.StartAsync("r5notice");
        await h.Ok(HttpMethod.Post, "/notifications/preview", "owner", new { title = "Title", body = "Body", audience = "riders" });
        var before = await h.Snapshot();
        var result = await h.Send(HttpMethod.Post, "/notifications/preview", "owner", new { title = "bad\0title", body = "Body", audience = "riders" });
        var after = await h.Snapshot();
        Assert.Equal(before.OrderBy(x => x.Key).ToArray(), after.OrderBy(x => x.Key).ToArray());
        Assert.True(result.Status is 400 or 422, $"Expected client validation error, got {result.Status}: {result.Text}");
        await using var db = h.Context();
        Assert.Single(await db.Set<NoticeDraft>().ToListAsync());
    }

    [PostgresFact]
    public async Task NoticeBodyWithEmbeddedNulMustReturnClientErrorAndRollback()
    {
        await using var h = await CHost.StartAsync("r5body");
        await h.Ok(HttpMethod.Post, "/notifications/preview", "owner", new { title = "Title", body = "Body", audience = "riders" });
        await h.Unchanged(async () =>
        {
            await h.Invalid(HttpMethod.Post, "/notifications/preview", "owner",
                new { title = "Title", body = "bad\0body", audience = "riders" });
        });
    }

    [PostgresFact]
    public async Task RefusedExpenseDoesNotPoisonNextValidRequest()
    {
        await using var h = await CHost.StartAsync("r5recovery");
        await h.Invalid(HttpMethod.Post, "/expenses", "captain", new
        {
            amount = new { minorUnits = -1, currency = "YER" },
            category = "fuel", incurredAt = h.Clock.Now.AddMinutes(-1)
        });
        await h.Ok(HttpMethod.Post, "/expenses", "captain", new
        {
            amount = new { minorUnits = 100, currency = "YER" },
            category = "fuel", incurredAt = h.Clock.Now.AddMinutes(-1)
        });
        await using var db = h.Context();
        Assert.Single(await db.Set<CaptainExpense>().ToListAsync());
    }
}
