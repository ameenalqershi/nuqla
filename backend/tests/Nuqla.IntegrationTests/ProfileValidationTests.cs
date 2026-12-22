using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Nuqla.Contracts.V1;

public sealed class ProfileValidationTests
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return Wire.Decode<T>(await response.Content.ReadAsStringAsync());
    }

    private static async Task SignIn(IdentityTestHost host, HttpClient client)
    {
        var challenge = await Read<OtpChallenge>(await client.PostAsJsonAsync("/api/v1/auth/otp",
            new { phone = IdentityTestHost.Phone(), role = "rider", purpose = "signIn" }));
        var session = await Read<Session>(await client.PostAsJsonAsync("/api/v1/auth/otp/verify",
            new { challengeId = challenge.ChallengeId, code = host.Sms.Codes[challenge.ChallengeId] }));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
    }

    private static async Task<HttpResponseMessage> Update(HttpClient client, long version, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/me")
            { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("If-Match", version.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return await client.SendAsync(request);
    }

    [PostgresFact]
    public async Task InvalidProfileValuesDoNotMutateAccountOrConsumeVersion()
    {
        await using var host = new IdentityTestHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        await SignIn(host, client);
        var initial = await Read<Profile>(await client.GetAsync("/api/v1/me"));
        var saved = await Read<Profile>(await Update(client, initial.Version,
            new { fullName = "Valid Rider", email = "rider@example.test", emergencyPhone = "+967712345678" }));
        object[] invalid =
        [
            new { fullName = "Changed", email = "Display Name <other@example.test>" },
            new { fullName = "Changed", email = "other@example.test (comment)" },
            new { fullName = "Changed", emergencyPhone = "+967712345678\n" },
            new { fullName = "Changed\tName" },
            new { fullName = "12345" },
            new { fullName = "Changed", email = "other@host" },
            // Nobody answers for themselves in an emergency.
            new { fullName = "Changed", emergencyPhone = initial.Phone }
        ];
        foreach (var body in invalid)
        {
            using var response = await Update(client, saved.Version, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(saved, await Read<Profile>(await client.GetAsync("/api/v1/me")));
        }

        var corrected = await Read<Profile>(await Update(client, saved.Version,
            new { fullName = "Corrected Rider", email = "corrected@example.test" }));
        Assert.Equal(saved.Version + 1, corrected.Version);
        Assert.Equal("corrected@example.test", corrected.Email);
        Assert.Equal(corrected, await Read<Profile>(await client.GetAsync("/api/v1/me")));

        using var other = host.CreateClient();
        await SignIn(host, other);
        var otherProfile = await Read<Profile>(await other.GetAsync("/api/v1/me"));
        Assert.NotEqual(corrected.Id, otherProfile.Id);
        Assert.Null(otherProfile.Email);
    }
}
