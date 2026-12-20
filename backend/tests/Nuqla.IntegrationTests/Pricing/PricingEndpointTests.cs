using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Pricing;

public sealed class PricingEndpointTests
{
    [PostgresFact]
    public async Task ListRequiresRealSessionAndExactPermissionAndPaginatesLatestStoredRevisions()
    {
        await using var host = new IdentityTestHost();
        await host.InitializeAsync();
        var now = host.Clock.Now;
        var id = Guid.NewGuid();
        var zone = Guid.NewGuid();
        var category = Guid.NewGuid();

        string authorized, denied, rider, captain;
        var readerId = Guid.Empty;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<NuqlaDbContext>();
            var sessions = services.GetRequiredService<SessionService>();
            string Token(string role, params string[] permissions)
            {
                var account = new UserAccount(Guid.NewGuid(), "prc:" + Guid.NewGuid().ToString("N")[..16], role, now);
                if (role == "control") account.SetPermissions(permissions);
                if (permissions.Contains("prc-01.listPricing")) readerId = account.Id;
                db.Add(account);
                return sessions.Create(account).AccessToken;
            }
            authorized = Token("control", "prc-01.listPricing");
            denied = Token("control", "prc-01.updatePricing");
            rider = Token("rider");
            captain = Token("captain");
            db.Add(new FareTariff(id, zone, category, 1, 100, 200, 60, 0, 30, 15000, 1250, now, true));
            db.Add(new FareTariff(id, zone, category, 2, 300, 200, 60, 0, 30, 15000, 1250, now.AddMinutes(1), true));
            // Staff list only the tariffs they may reach: here one exact grant.
            db.Add(new ResourceGrant(readerId, "prc-01.listPricing", "tariff", id, Guid.NewGuid(), now));
            await services.GetRequiredService<IUnitOfWork>().SaveAsync(default);
        }

        using var client = host.CreateClient();
        const string path = "/api/v1/pricing-rules";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
        foreach (var token in new[] { denied, rider, captain })
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authorized);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path + "?limit=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path + "?limit=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path + "?cursor=not-a-uuid")).StatusCode);

        var seen = new HashSet<Guid>();
        PricingRule? found = null;
        string? cursor = null;
        do
        {
            var response = await client.GetAsync(path + "?limit=1" + (cursor is null ? "" : "&cursor=" + cursor));
            response.EnsureSuccessStatusCode();
            Assert.True(response.Headers.CacheControl?.NoStore);
            var page = WireValidator.FromEmbeddedContract().Decode<PricingRulePage>(await response.Content.ReadAsStringAsync());
            Assert.True(page.Items.Count <= 1);
            foreach (var rule in page.Items)
            {
                Assert.True(seen.Add(rule.Id), "Pagination must not repeat tariff identifiers.");
                if (rule.Id == id) found = rule;
            }
            cursor = page.NextCursor;
        } while (cursor is not null);
        Assert.NotNull(found);
        Assert.Equal(2L, found.Version);
        Assert.Equal(new Money(300, "YER"), found.BaseFare);
        Assert.Equal(zone, found.ZoneId);
        Assert.Equal(category, found.CategoryId);

        // Verify the actual default Program host, not an opt-in test host.
        // Permission to update alone must not activate the blocked write route.
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", denied);
        using (var update = await client.PutAsJsonAsync(path + "/" + id, new { }))
            Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rider);
        foreach (var quotePath in new[] { "/api/v1/fare-quotes", "/api/v1/fare-quotes/options" })
        {
            using var response = await client.PostAsJsonAsync(quotePath, new { });
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            Assert.Equal(2, await db.Set<FareTariff>().CountAsync(t => t.Id == id));
            var reader = await db.Set<UserAccount>().SingleAsync(a => a.Id == readerId);
            reader.SetPermissions([]);
            await db.SaveChangesAsync();
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authorized);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
        host.Clock.Now = now.AddMinutes(16);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
    }
}
