using System.Net;
using Nuqla.Contracts.V1;
using static Nuqla.IntegrationTests.Security.SessionSecuritySupport;

namespace Nuqla.IntegrationTests.Security;

public sealed class SessionFamilyTests
{
    [PostgresFact]
    public async Task ConcurrentRefreshRevokesTheContendedFamilyAndPreservesIndependentLogin()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var phone = IdentityTestHost.Phone();
        var first = await SignIn(host, client, phone);
        var family = Assert.Single(await Sessions(host, first.ActorId)).FamilyId;
        host.Clock.Now = host.Clock.Now.AddSeconds(61);
        var independent = await SignIn(host, client, phone);

        var responses = await Task.WhenAll(Refresh(client, first.RefreshToken), Refresh(client, first.RefreshToken));
        var winner = await Read<Session>(Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK));
        await Problem(Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Unauthorized),
            HttpStatusCode.Unauthorized, "invalid_or_expired_token");
        foreach (var session in new[] { first, winner })
        {
            await Problem(await Profile(client, session.AccessToken), HttpStatusCode.Unauthorized, "authentication_required");
            await Problem(await Refresh(client, session.RefreshToken), HttpStatusCode.Unauthorized, "invalid_or_expired_token");
        }

        var stored = await Sessions(host, first.ActorId);
        Assert.Equal(3, stored.Count);
        Assert.Equal(2, stored.Count(session => session.FamilyId == family));
        Assert.All(stored.Where(session => session.FamilyId == family), session => Assert.NotNull(session.RevokedAt));
        Assert.Null(Assert.Single(stored, session => session.FamilyId != family).RevokedAt);
        Assert.Equal(first.ActorId, (await Read<Profile>(await Profile(client, independent.AccessToken))).Id);
        Assert.Equal(first.ActorId, (await Read<Session>(await Refresh(client, independent.RefreshToken))).ActorId);
    }

    [PostgresFact]
    public async Task ReplayingAnAncestorRevokesAllDescendantsButNotAnotherFamilyForTheSameActor()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var phone = IdentityTestHost.Phone();
        var ancestor = await SignIn(host, client, phone);
        var family = Assert.Single(await Sessions(host, ancestor.ActorId)).FamilyId;
        var child = await Read<Session>(await Refresh(client, ancestor.RefreshToken));
        var descendant = await Read<Session>(await Refresh(client, child.RefreshToken));
        host.Clock.Now = host.Clock.Now.AddSeconds(61);
        var independent = await SignIn(host, client, phone);
        Assert.Equal(ancestor.ActorId, (await Read<Profile>(await Profile(client, descendant.AccessToken))).Id);

        await Problem(await Refresh(client, ancestor.RefreshToken), HttpStatusCode.Unauthorized, "invalid_or_expired_token");
        foreach (var session in new[] { ancestor, child, descendant })
        {
            await Problem(await Profile(client, session.AccessToken), HttpStatusCode.Unauthorized, "authentication_required");
            await Problem(await Refresh(client, session.RefreshToken), HttpStatusCode.Unauthorized, "invalid_or_expired_token");
        }
        var stored = await Sessions(host, ancestor.ActorId);
        Assert.Equal(4, stored.Count);
        Assert.Equal(3, stored.Count(session => session.FamilyId == family));
        Assert.All(stored.Where(session => session.FamilyId == family), session => Assert.NotNull(session.RevokedAt));
        Assert.Null(Assert.Single(stored, session => session.FamilyId != family).RevokedAt);
        Assert.Equal(ancestor.ActorId, (await Read<Profile>(await Profile(client, independent.AccessToken))).Id);
        Assert.Equal(ancestor.ActorId, (await Read<Session>(await Refresh(client, independent.RefreshToken))).ActorId);
    }

    [PostgresFact]
    public async Task LogoutIsDurableAcrossHostsAndDoesNotRevokeAnIndependentLogin()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var phone = IdentityTestHost.Phone();
        var first = await SignIn(host, client, phone);
        var family = Assert.Single(await Sessions(host, first.ActorId)).FamilyId;
        var rotated = await Read<Session>(await Refresh(client, first.RefreshToken));
        host.Clock.Now = host.Clock.Now.AddSeconds(61);
        var independent = await SignIn(host, client, phone);

        using (var response = await Authorized(client, HttpMethod.Post, "/api/v1/auth/logout", rotated.AccessToken))
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        await using var restarted = CreateHost();
        restarted.Clock.Now = host.Clock.Now;
        await restarted.InitializeAsync();
        using var freshClient = restarted.CreateClient();
        foreach (var session in new[] { first, rotated })
        {
            await Problem(await Profile(freshClient, session.AccessToken), HttpStatusCode.Unauthorized, "authentication_required");
            await Problem(await Refresh(freshClient, session.RefreshToken), HttpStatusCode.Unauthorized, "invalid_or_expired_token");
        }
        var stored = await Sessions(restarted, first.ActorId);
        Assert.Equal(3, stored.Count);
        Assert.All(stored.Where(session => session.FamilyId == family), session => Assert.NotNull(session.RevokedAt));
        Assert.Null(Assert.Single(stored, session => session.FamilyId != family).RevokedAt);
        Assert.Equal(first.ActorId, (await Read<Profile>(await Profile(freshClient, independent.AccessToken))).Id);
        Assert.Equal(first.ActorId, (await Read<Session>(await Refresh(freshClient, independent.RefreshToken))).ActorId);
    }
}
