using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;
using static Nuqla.IntegrationTests.Security.SessionSecuritySupport;

namespace Nuqla.IntegrationTests.AdversarialIntegrity;

public sealed class HttpIntegrityTests
{
    [PostgresFact]
    public async Task Access_token_cannot_read_profile_before_session_issuance()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var session = await SignIn(host, client);
        var row = Assert.Single(await Sessions(host, session.ActorId));
        // Prove the normal positive control first, using the same token and route.
        Assert.Equal(session.ActorId, (await Read<Profile>(await Profile(client, session.AccessToken))).Id);
        host.Clock.Now = row.CreatedAt.AddSeconds(-1);
        using var response = await Profile(client, session.AccessToken);
        var actual = (int)response.StatusCode;
        Assert.True(actual == 401, $"Expected 401 before session creation; actual HTTP {actual}; creation={row.CreatedAt:O}, clock={host.Clock.Now:O}");
    }

    [PostgresFact]
    public async Task Refresh_before_issuance_must_not_rotate_or_create_a_session()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var session = await SignIn(host, client);
        var initial = Assert.Single(await Sessions(host, session.ActorId));
        host.Clock.Now = initial.CreatedAt.AddSeconds(-1);
        using var response = await Refresh(client, session.RefreshToken);
        var rows = await Sessions(host, session.ActorId);
        var original = rows.Single(x => x.Id == initial.Id);
        Assert.True(response.StatusCode == HttpStatusCode.Unauthorized && rows.Count == 1 && original.UsedAt is null && original.RevokedAt is null,
            $"Expected 401 and unchanged row; actual HTTP {(int)response.StatusCode}, sessions={rows.Count}, old used={original.UsedAt:O}, old revoked={original.RevokedAt:O}, created={initial.CreatedAt:O}");
    }

    [PostgresFact]
    public async Task Twelve_profile_updates_with_same_revision_commit_exactly_once()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var session = await SignIn(host,client);
        var original = await Read<Profile>(await Profile(client, session.AccessToken));
        async Task<(int Status, string Name)> Change(int index)
        {
            var name = $"Concurrent Rider {index}";
            using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/me")
                { Content = JsonContent.Create(new { fullName = name }) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
            request.Headers.TryAddWithoutValidation("If-Match", original.Version.ToString());
            using var response = await client.SendAsync(request);
            return ((int)response.StatusCode, name);
        }
        var outcomes = await Task.WhenAll(Enumerable.Range(0,12).Select(Change));
        var winner = Assert.Single(outcomes, x => x.Status == 200);
        Assert.All(outcomes.Where(x => x.Status != 200), x => Assert.Equal(412, x.Status));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var stored = await db.Set<UserAccount>().AsNoTracking().SingleAsync(a => a.Id == session.ActorId);
        Assert.Equal(((long)original.Version + 1, winner.Name), (stored.Version, stored.FullName));
    }

    [PostgresFact]
    public async Task Wrong_access_token_and_anonymous_profile_never_disclose_account()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var session = await SignIn(host, client);
        using var a = await client.GetAsync("/api/v1/me");
        using var b = await Profile(client, new string('x', 64));
        Assert.Equal(HttpStatusCode.Unauthorized, a.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, b.StatusCode);
        Assert.Equal(session.ActorId,(await Read<Profile>(await Profile(client,session.AccessToken))).Id);
    }
}
