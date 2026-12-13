using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;

public sealed class IdentityRuntimeTests
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();
    private static async Task<T> Read<T>(HttpResponseMessage response)
    { response.EnsureSuccessStatusCode(); return Wire.Decode<T>(await response.Content.ReadAsStringAsync()); }
    private static async Task<OtpChallenge> Challenge(HttpClient client, string phone, string role = "rider")
        => await Read<OtpChallenge>(await client.PostAsJsonAsync("/api/v1/auth/otp", new { phone, role, purpose = "signIn" }));
    private static async Task<Session> SignIn(IdentityTestHost host, HttpClient client, string? phone = null, string role = "rider")
    {
        var challenge = await Challenge(client, phone ?? IdentityTestHost.Phone(), role);
        return await Read<Session>(await client.PostAsJsonAsync("/api/v1/auth/otp/verify", new { challengeId = challenge.ChallengeId, code = host.Sms.Codes[challenge.ChallengeId] }));
    }
    [PostgresFact]
    public async Task OtpCreatesPrivateDurableAccountAndCannotBeReplayed()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync(); using var client = host.CreateClient();
        var phone = IdentityTestHost.Phone(); var challenge = await Challenge(client, phone);
        var code = host.Sms.Codes[challenge.ChallengeId];
        var request = new { challengeId = challenge.ChallengeId, code };
        var session = await Read<Session>(await client.PostAsJsonAsync("/api/v1/auth/otp/verify", request));
        Assert.Equal("rider", session.Role); Assert.Empty(session.Permissions);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/otp/verify", request)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        var profile = await Read<Profile>(await client.GetAsync("/api/v1/me")); Assert.Equal(phone, profile.Phone);
        await using var scope = host.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var stored = await db.Set<LoginChallenge>().SingleAsync(x => x.Id == challenge.ChallengeId);
        Assert.True(stored.Consumed); Assert.NotEqual(code, stored.CodeHash);
        var storedSession = await db.Set<LoginSession>().SingleAsync(x => x.ActorId == session.ActorId);
        Assert.NotEqual(session.AccessToken, storedSession.AccessHash); Assert.NotEqual(session.RefreshToken, storedSession.RefreshHash);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
    }
    [PostgresFact]
    public async Task AttemptsExpiryAndResendAreEnforcedByDatabaseState()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync(); using var client = host.CreateClient();
        var phone = IdentityTestHost.Phone(); var challenge = await Challenge(client, phone);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/v1/auth/otp", new { phone, role = "rider", purpose = "signIn" })).StatusCode);
        var correct = host.Sms.Codes[challenge.ChallengeId]; var wrong = correct == "000000" ? "000001" : "000000";
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/otp/verify", new { challengeId = challenge.ChallengeId, code = wrong })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/otp/verify", new { challengeId = challenge.ChallengeId, code = correct })).StatusCode);
        host.Clock.Now = host.Clock.Now.AddMinutes(2); var next = await Challenge(client, phone);
        host.Clock.Now = host.Clock.Now.AddMinutes(6);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/otp/verify", new { challengeId = next.ChallengeId, code = host.Sms.Codes[next.ChallengeId] })).StatusCode);
    }
    [PostgresFact]
    public async Task ConcurrentVerificationCreatesExactlyOneSession()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync(); using var client = host.CreateClient();
        var c = await Challenge(client, IdentityTestHost.Phone()); var body = new { challengeId = c.ChallengeId, code = host.Sms.Codes[c.ChallengeId] };
        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => client.PostAsJsonAsync("/api/v1/auth/otp/verify", body)));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK); Assert.Single(responses, r => r.StatusCode == HttpStatusCode.BadRequest);
    }
    [PostgresFact]
    public async Task RefreshReplayRevokesWholeFamilyIncludingNewToken()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync(); using var client = host.CreateClient();
        var first = await SignIn(host, client);
        var second = await Read<Session>(await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = first.RefreshToken }));
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = first.RefreshToken })).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
    }
    [PostgresFact]
    public async Task ProfilesUseOwnershipStrictValidationAndOptimisticConcurrency()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync(); using var client = host.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/otp", new { phone = IdentityTestHost.Phone(), role = "control", purpose = "signIn" })).StatusCode);
        var session = await SignIn(host, client); client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        using var update = new HttpRequestMessage(HttpMethod.Put, "/api/v1/me") { Content = JsonContent.Create(new { fullName = "عميل نقلة", email = "rider@example.test" }) };
        update.Headers.TryAddWithoutValidation("If-Match", "1");
        var response = await client.SendAsync(update); var profile = await Read<Profile>(response);
        Assert.Equal(2, profile.Version); Assert.Equal("\"2\"", response.Headers.ETag?.Tag);
        using var stale = new HttpRequestMessage(HttpMethod.Put, "/api/v1/me") { Content = JsonContent.Create(new { fullName = "اسم قديم" }) };
        stale.Headers.TryAddWithoutValidation("If-Match", "1"); Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.SendAsync(stale)).StatusCode);
        var second = await SignIn(host, client); client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.AccessToken);
        var other = await Read<Profile>(await client.GetAsync("/api/v1/me")); Assert.NotEqual(profile.Id, other.Id); Assert.Empty(other.FullName);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/v1/me/preferences", new { language = "ar", pushEnabled = true, marketingEnabled = false, unexpected = true })).StatusCode);
    }
}
