using Microsoft.EntityFrameworkCore;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Regression.Round06;

public sealed class ProviderPaginationTests
{
    [PostgresFact]
    public Task RiderCanTraverseAllProvidersWithPageSizeOne() => A3World.Run(w => Traverse(w, w.Rider, 1));

    [PostgresFact]
    public Task CaptainCanTraverseAllProvidersWithPageSizeTwo() => A3World.Run(w => Traverse(w, w.Captain, 2));

    [PostgresFact]
    public Task FullProviderPageHasNoContinuationAndUniqueIdentities() => A3World.Run(async w =>
    {
        var page = await w.Get<RiderPaymentProviderPage>(w.Rider, "payment-providers/available?limit=100");
        Assert.True(page.Items.Count > 2);
        Assert.Equal(page.Items.Count, page.Items.Select(x => x.Id).Distinct().Count());
        Assert.Null(page.NextCursor);
    });

    private static async Task Traverse(A3World w, UserAccount actor, int size)
    {
        var all = await w.Get<RiderPaymentProviderPage>(actor, "payment-providers/available?limit=100");
        Assert.True(all.Items.Count > size);
        var found = new List<Guid>();
        var cursors = new HashSet<string>();
        string? cursor = null;
        do
        {
            var path = $"payment-providers/available?limit={size}" +
                (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor));
            var page = await w.Get<RiderPaymentProviderPage>(actor, path);
            Assert.InRange(page.Items.Count, 1, size);
            found.AddRange(page.Items.Select(x => x.Id));
            cursor = page.NextCursor;
            if (cursor is not null) Assert.True(cursors.Add(cursor), "Cursor repeated");
            Assert.True(found.Count <= all.Items.Count, "Pagination duplicated providers");
        } while (cursor is not null);
        Assert.Equal(all.Items.Select(x => x.Id).OrderBy(x => x), found.OrderBy(x => x));
        Assert.Equal(found.Count, found.Distinct().Count());
        await w.Balanced();
    }
}
