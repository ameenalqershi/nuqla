using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Places;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.AdversarialState;

/// <summary>Beyond the cases of #114: the same causes through the query string and the other forms of If-Match.</summary>
public sealed class RequestTextTests
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();

    [PostgresFact]
    public async Task Text_the_database_cannot_store_is_refused_in_the_query_too()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync(); using var client = host.CreateClient();
        await SignIn(host, client);
        foreach (var query in new[] { "?cursor=a%00b", "?a%00=1", "?cursor=%ED%A0%80" })
        {
            using var response = await client.GetAsync("/api/v1/me/places" + query);
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{query}: {(int)response.StatusCode} {text}");
        }
        using var fine = await client.GetAsync("/api/v1/me/places?limit=5");
        Assert.Equal(HttpStatusCode.OK, fine.StatusCode);
    }

    [PostgresFact]
    public async Task If_match_is_the_version_alone_or_one_strong_tag_and_nothing_else()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync(); using var client = host.CreateClient();
        await SignIn(host, client);
        var input = new SavePlace("test home", "home", new Address(Guid.NewGuid(), "test city", "test street", new GeoPoint(15.33, 44.2)));
        var place = await Read<SavedPlace>(await Send(client, HttpMethod.Post, "/api/v1/me/places", input, key: Guid.NewGuid().ToString("N")));
        var path = "/api/v1/me/places/" + place.Id;
        foreach (var header in new[] { "W/\"1\"", "1, 2", "\"1\", \"1\"", "+1", "01x", "\"\"", "99999999999999999999" })
        {
            using var refused = await Send(client, HttpMethod.Put, path, input with { Label = "changed" }, version: header);
            Assert.True(refused.StatusCode == HttpStatusCode.BadRequest, $"{header}: {(int)refused.StatusCode}");
        }
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var stored = await scope.ServiceProvider.GetRequiredService<NuqlaDbContext>().Set<SavedLocation>().AsNoTracking().SingleAsync(p => p.Id == place.Id);
            Assert.Equal((1L, "test home"), (stored.Version, stored.Label));
        }
        // Both forms the apps send still work.
        Assert.Equal(2L, (await Read<SavedPlace>(await Send(client, HttpMethod.Put, path, input with { Label = "quoted" }, version: "\"1\""))).Version);
        Assert.Equal(3L, (await Read<SavedPlace>(await Send(client, HttpMethod.Put, path, input with { Label = "bare" }, version: "2"))).Version);
    }

    [PostgresFact]
    public async Task A_required_header_is_refused_before_the_body_or_the_resource_is_looked_at()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync(); using var client = host.CreateClient();
        await SignIn(host, client);
        var invalid = new { label = "", kind = "nowhere" };
        var missing = "/api/v1/me/places/" + Guid.NewGuid();
        foreach (var (method, path, key, version, message) in new[]
        {
            (HttpMethod.Post, "/api/v1/me/places", (string?)null, (string?)null, "يلزم مفتاح طلب صالح لمنع تكرار العملية"),
            (HttpMethod.Post, "/api/v1/me/places", "short", null, "يلزم مفتاح طلب صالح لمنع تكرار العملية"),
            (HttpMethod.Put, missing, null, null, "يلزم إرسال إصدار البيانات في If-Match"),
            (HttpMethod.Put, missing, null, "\"1", "يلزم إرسال إصدار البيانات في If-Match"),
        })
        {
            using var response = await Send(client, method, path, invalid, key, version);
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest && text.Contains(message), $"{method} {path}: {(int)response.StatusCode} {text}");
        }
        // With the header right, the same requests reach the body and the resource.
        using (var body = await Send(client, HttpMethod.Post, "/api/v1/me/places", invalid, Guid.NewGuid().ToString("N")))
            Assert.DoesNotContain("يلزم مفتاح طلب", await body.Content.ReadAsStringAsync());
        var input = new SavePlace("test home", "home", new Address(Guid.NewGuid(), "test city", "test street", new GeoPoint(15.33, 44.2)));
        using (var gone = await Send(client, HttpMethod.Put, missing, input, version: "1"))
            Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        using var r = response; var json = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {json}");
        return Wire.Decode<T>(json);
    }

    private static async Task SignIn(IdentityTestHost host, HttpClient client)
    {
        var challenge = await Read<OtpChallenge>(await client.PostAsJsonAsync("/api/v1/auth/otp", new { phone = IdentityTestHost.Phone(), role = "rider", purpose = "signIn" }));
        var session = await Read<Session>(await client.PostAsJsonAsync("/api/v1/auth/otp/verify", new { challengeId = challenge.ChallengeId, code = host.Sms.Codes[challenge.ChallengeId] }));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, object? body = null, string? key = null, string? version = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (key is not null) request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        if (version is not null) request.Headers.TryAddWithoutValidation("If-Match", version);
        return await client.SendAsync(request);
    }
}
