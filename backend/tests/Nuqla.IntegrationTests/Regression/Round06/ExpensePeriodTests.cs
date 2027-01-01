using Nuqla.Contracts.V1;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Regression.Round06;

public sealed class ExpensePeriodTests
{
    private static string Period(DateTimeOffset from, DateTimeOffset to) =>
        "expenses/summary?from=" + Uri.EscapeDataString(from.ToString("O")) +
        "&to=" + Uri.EscapeDataString(to.ToString("O"));

    // Adjacent reporting windows should be additive, without double counting the boundary.
    // This tests a proposed consistency invariant: the expense contract does not specify inclusivity.
    [PostgresFact]
    public Task AdjacentExpenseWindowsDoNotDoubleCountBoundary() => A3World.Run(async w =>
    {
        var middle = w.Clock.Now.AddMinutes(-10);
        var start = middle.AddMinutes(-10);
        var end = middle.AddMinutes(10);
        await w.Post<Expense>(w.Captain, "expenses", new ExpenseInput(new Money(1000, "YER"), "fuel", middle));
        var left = await w.Get<ExpenseSummary>(w.Captain, Period(start, middle));
        var right = await w.Get<ExpenseSummary>(w.Captain, Period(middle, end));
        var whole = await w.Get<ExpenseSummary>(w.Captain, Period(start, end));
        Assert.Equal(whole.TotalExpenses.MinorUnits, left.TotalExpenses.MinorUnits + right.TotalExpenses.MinorUnits);
    });

    [PostgresFact]
    public Task EqualTimestampExpensePaginationReturnsEachRowExactlyOnce() => A3World.Run(async w =>
    {
        var at = w.Clock.Now.AddMinutes(-1);
        var ids = new List<Guid>();
        for (var i = 1; i <= 5; i++)
            ids.Add((await w.Post<Expense>(w.Captain, "expenses", new ExpenseInput(new Money(i * 100, "YER"), "fuel", at))).Id);
        var found = new List<Guid>();
        var cursors = new HashSet<string>();
        string? cursor = null;
        do
        {
            var page = await w.Get<ExpensePage>(w.Captain, "expenses?limit=2" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
            found.AddRange(page.Items.Select(x => x.Id));
            cursor = page.NextCursor;
            if (cursor is not null) Assert.True(cursors.Add(cursor));
            Assert.True(found.Count <= ids.Count);
        } while (cursor is not null);
        Assert.Equal(ids.OrderBy(x => x), found.OrderBy(x => x));
    });

    [PostgresFact]
    public Task ExpenseDeletionChangesSummaryExactlyOnceWithoutMovingWalletFunds() => A3World.Run(async w =>
    {
        var at = w.Clock.Now.AddMinutes(-1);
        var path = Period(at.AddMinutes(-1), w.Clock.Now);
        var old = await w.Get<ExpenseSummary>(w.Captain, path);
        var wallet = await w.Balance(w.Captain);
        var expense = await w.Post<Expense>(w.Captain, "expenses", new ExpenseInput(new Money(700, "YER"), "fuel", at));
        var added = await w.Get<ExpenseSummary>(w.Captain, path);
        Assert.Equal(old.TotalExpenses.MinorUnits + 700, added.TotalExpenses.MinorUnits);
        Assert.Equal(old.NetAfterExpenses.MinorUnits - 700, added.NetAfterExpenses.MinorUnits);
        using var deleted = await w.Send(w.Captain, HttpMethod.Delete, $"expenses/{expense.Id}");
        Assert.Equal(System.Net.HttpStatusCode.NoContent, deleted.StatusCode);
        var restored = await w.Get<ExpenseSummary>(w.Captain, path);
        Assert.Equal(old, restored);
        await w.Refused(System.Net.HttpStatusCode.NotFound, "not_found",
            w.Send(w.Captain, HttpMethod.Delete, $"expenses/{expense.Id}"));
        Assert.Equal(wallet, await w.Balance(w.Captain));
        await w.Balanced();
    });
}
