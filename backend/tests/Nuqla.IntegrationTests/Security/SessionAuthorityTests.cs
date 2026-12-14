using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Http;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using static Nuqla.IntegrationTests.Security.SessionSecuritySupport;

namespace Nuqla.IntegrationTests.Security;

public sealed class SessionAuthorityTests
{
    [PostgresFact]
    public async Task AccessExpiresAtExactBoundaryWhileRefreshRemainsUsable()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var session = await SignIn(host, client);
        var stored = Assert.Single(await Sessions(host, session.ActorId));
        Assert.Equal(session.ExpiresAt, stored.AccessExpiresAt);

        host.Clock.Now = stored.AccessExpiresAt.AddTicks(-10);
        Assert.Equal(session.ActorId, (await Read<Profile>(await Profile(client, session.AccessToken))).Id);
        host.Clock.Now = stored.AccessExpiresAt;
        await Problem(await Profile(client, session.AccessToken), HttpStatusCode.Unauthorized, "authentication_required");

        var rotated = await Read<Session>(await Refresh(client, session.RefreshToken));
        Assert.Equal(session.ActorId, rotated.ActorId);
        Assert.True(rotated.ExpiresAt > session.ExpiresAt);
        Assert.Equal(session.ActorId, (await Read<Profile>(await Profile(client, rotated.AccessToken))).Id);
        await Problem(await Profile(client, session.AccessToken), HttpStatusCode.Unauthorized, "authentication_required");
    }

    [PostgresFact]
    public async Task RefreshExpiresAtExactBoundaryWithoutIssuingOrConsumingSession()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var before = await SignIn(host, client);
        var atBoundary = await SignIn(host, client);
        var stored = Assert.Single(await Sessions(host, atBoundary.ActorId));
        Assert.Equal(stored.RefreshExpiresAt, Assert.Single(await Sessions(host, before.ActorId)).RefreshExpiresAt);

        host.Clock.Now = stored.RefreshExpiresAt.AddTicks(-10);
        var renewed = await Read<Session>(await Refresh(client, before.RefreshToken));
        Assert.Equal(before.ActorId, renewed.ActorId);
        host.Clock.Now = stored.RefreshExpiresAt;
        await Problem(await Refresh(client, atBoundary.RefreshToken), HttpStatusCode.Unauthorized, "invalid_or_expired_token");
        await Problem(await Profile(client, atBoundary.AccessToken), HttpStatusCode.Unauthorized, "authentication_required");
        Assert.Equal(before.ActorId, (await Read<Profile>(await Profile(client, renewed.AccessToken))).Id);

        var unchanged = Assert.Single(await Sessions(host, atBoundary.ActorId));
        Assert.Null(unchanged.UsedAt);
        Assert.Null(unchanged.RevokedAt);
        Assert.Equal(stored.RefreshExpiresAt, unchanged.RefreshExpiresAt);
    }

    [PostgresFact]
    public async Task SuspensionBlocksEveryExistingSessionRefreshAndNewOtpSignIn()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var phone = IdentityTestHost.Phone();
        var first = await SignIn(host, client, phone);
        host.Clock.Now = host.Clock.Now.AddSeconds(61);
        var second = await SignIn(host, client, phone);
        var unrelated = await SignIn(host, client);
        Assert.Equal(first.ActorId, second.ActorId);
        await ChangeAccount(host, first.ActorId, account => account.Suspend());

        foreach (var session in new[] { first, second })
        {
            await Problem(await Profile(client, session.AccessToken), HttpStatusCode.Unauthorized, "authentication_required");
            await Problem(await Refresh(client, session.RefreshToken), HttpStatusCode.Unauthorized, "invalid_or_expired_token");
        }
        host.Clock.Now = host.Clock.Now.AddSeconds(61);
        var challenge = await Read<OtpChallenge>(await client.PostAsJsonAsync("/api/v1/auth/otp",
            new { phone, role = "rider", purpose = "signIn" }));
        await Problem(await client.PostAsJsonAsync("/api/v1/auth/otp/verify",
            new { challengeId = challenge.ChallengeId, code = host.Sms.Codes[challenge.ChallengeId] }),
            HttpStatusCode.Forbidden, "forbidden");
        Assert.Equal(2, (await Sessions(host, first.ActorId)).Count);
        Assert.Equal(unrelated.ActorId, (await Read<Profile>(await Profile(client, unrelated.AccessToken))).Id);
    }

    [PostgresFact]
    public async Task AccessAndRefreshTokensCannotBeInterchangedOrInvalidateValidTokens()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var session = await SignIn(host, client);

        await Problem(await Profile(client, session.RefreshToken), HttpStatusCode.Unauthorized, "authentication_required");
        await Problem(await Refresh(client, session.AccessToken), HttpStatusCode.Unauthorized, "invalid_or_expired_token");
        var stored = Assert.Single(await Sessions(host, session.ActorId));
        Assert.Null(stored.UsedAt);
        Assert.Null(stored.RevokedAt);
        Assert.Equal(session.ActorId, (await Read<Profile>(await Profile(client, session.AccessToken))).Id);
        var rotated = await Read<Session>(await Refresh(client, session.RefreshToken));
        Assert.Equal(session.ActorId, (await Read<Profile>(await Profile(client, rotated.AccessToken))).Id);
    }

    [PostgresFact]
    public async Task ExistingControlSessionReadsCurrentPermissionsEvenInAnAlreadyUsedScope()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        var permissions = OperationAuthorization.AllControlPermissions().Take(2).ToArray();
        Assert.Equal(2, permissions.Length);
        Session session;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            // Administrative provisioning has no public signup endpoint.
            var account = new UserAccount(Guid.NewGuid(), "admin:" + Guid.NewGuid().ToString("N")[..12], "control", host.Clock.Now);
            account.SetPermissions([permissions[0]]);
            scope.ServiceProvider.GetRequiredService<IIdentityRepository>().Add(account);
            session = scope.ServiceProvider.GetRequiredService<SessionService>().Create(account);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveAsync(default);
        }

        await using var authorityScope = host.Services.CreateAsyncScope();
        var authority = authorityScope.ServiceProvider.GetRequiredService<SessionService>();
        var initial = Assert.IsType<AuthenticatedActor>(await authority.AuthenticateAsync(session.AccessToken, default));
        Assert.Equal([permissions[0]], initial.Permissions);

        await ChangeAccount(host, session.ActorId, account => account.SetPermissions([permissions[1]]));
        var changed = Assert.IsType<AuthenticatedActor>(await authority.AuthenticateAsync(session.AccessToken, default));
        Assert.Equal(initial.SessionId, changed.SessionId);
        Assert.Equal([permissions[1]], changed.Permissions);

        await ChangeAccount(host, session.ActorId, account => account.SetPermissions([]));
        Assert.Empty(Assert.IsType<AuthenticatedActor>(await authority.AuthenticateAsync(session.AccessToken, default)).Permissions);
        using var client = host.CreateClient();
        Assert.Empty((await Read<Session>(await Refresh(client, session.RefreshToken))).Permissions);
        Assert.Null(await authority.AuthenticateAsync(session.AccessToken, default));
    }
}
