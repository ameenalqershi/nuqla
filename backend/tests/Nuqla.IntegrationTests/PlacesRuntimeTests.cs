using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Nuqla.Contracts.V1;

public sealed class PlacesRuntimeTests
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();
    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {json}");
        return Wire.Decode<T>(json);
    }
    private static async Task SignIn(IdentityTestHost host, HttpClient client, string role = "rider")
    {
        var challenge = await Read<OtpChallenge>(await client.PostAsJsonAsync("/api/v1/auth/otp", new { phone = IdentityTestHost.Phone(), role, purpose = "signIn" }));
        var session = await Read<Session>(await client.PostAsJsonAsync("/api/v1/auth/otp/verify", new { challengeId = challenge.ChallengeId, code = host.Sms.Codes[challenge.ChallengeId] }));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
    }
    private static SavePlace Input(string label = "المنزل") => new(label, "home",
        new Address(Guid.NewGuid(), "صنعاء", "شارع حدة، صنعاء", new GeoPoint(15.33, 44.2)));
    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, object? body, string? key = null, long? version = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        if (version is not null) request.Headers.Add("If-Match", $"\"{version}\"");
        return client.SendAsync(request);
    }
    [PostgresFact]
    public async Task PlacesAreDurablePrivateVersionedAndDeletable()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync();
        using var first = host.CreateClient(); using var second = host.CreateClient();
        await SignIn(host, first); await SignIn(host, second);
        var input = Input();
        var response = await Send(first, HttpMethod.Post, "/api/v1/me/places", input, Guid.NewGuid().ToString());
        var place = await Read<SavedPlace>(response); Assert.Equal("\"1\"", response.Headers.ETag?.Tag);
        Assert.Single((await Read<SavedPlacePage>(await first.GetAsync("/api/v1/me/places"))).Items);
        Assert.Empty((await Read<SavedPlacePage>(await second.GetAsync("/api/v1/me/places"))).Items);
        var path = "/api/v1/me/places/" + place.Id;
        Assert.Equal(HttpStatusCode.NotFound, (await Send(second, HttpMethod.Put, path, input, version: 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(second, HttpMethod.Delete, path, null, version: 1)).StatusCode);
        var updated = await Read<SavedPlace>(await Send(first, HttpMethod.Put, path, input with { Label = "منزلي الجديد" }, version: 1));
        Assert.Equal(2, updated.Version);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Send(first, HttpMethod.Put, path, input, version: 1)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Send(first, HttpMethod.Delete, path, null, version: 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(first, HttpMethod.Delete, path, null, version: 2)).StatusCode);
        Assert.Empty((await Read<SavedPlacePage>(await first.GetAsync("/api/v1/me/places"))).Items);
    }
    [PostgresFact]
    public async Task ConcurrentRetriesCreateOnePlaceAndRejectChangedPayload()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync(); using var client = host.CreateClient();
        await SignIn(host, client);
        var input = Input(); var key = Guid.NewGuid().ToString();
        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Send(client, HttpMethod.Post, "/api/v1/me/places", input, key)));
        var places = await Task.WhenAll(responses.Select(Read<SavedPlace>));
        Assert.Single(places.Select(p => p.Id).Distinct());
        Assert.Single((await Read<SavedPlacePage>(await client.GetAsync("/api/v1/me/places"))).Items);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(client, HttpMethod.Post, "/api/v1/me/places", input with { Label = "مختلف" }, key)).StatusCode);
    }
    [PostgresFact]
    public async Task PaginationDoesNotRepeatItemsAndInputIsBounded()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync(); using var client = host.CreateClient();
        await SignIn(host, client);
        for (var i = 0; i < 3; i++) await Read<SavedPlace>(await Send(client, HttpMethod.Post, "/api/v1/me/places", Input("مكان " + i), Guid.NewGuid().ToString()));
        var first = await Read<SavedPlacePage>(await client.GetAsync("/api/v1/me/places?limit=2"));
        Assert.Equal(2, first.Items.Count); Assert.NotNull(first.NextCursor);
        var second = await Read<SavedPlacePage>(await client.GetAsync("/api/v1/me/places?limit=2&cursor=" + first.NextCursor));
        Assert.Single(second.Items); Assert.Null(second.NextCursor);
        Assert.Equal(3, first.Items.Concat(second.Items).Select(p => p.Id).Distinct().Count());
        foreach (var query in new[] { "limit=0", "limit=101", "cursor=bad" })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/me/places?" + query)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Post, "/api/v1/me/places", Input(), "short")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Post, "/api/v1/me/places", Input(" "), Guid.NewGuid().ToString())).StatusCode);
        var invalid = Input() with { Address = Input().Address with { Point = new GeoPoint(100, 20) } };
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Post, "/api/v1/me/places", invalid, Guid.NewGuid().ToString())).StatusCode);
    }
    [PostgresFact]
    public async Task EmptyAddressIdentityIsRejectedWithoutPersistingOrChangingVersion()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync();
        using var client = host.CreateClient(); await SignIn(host, client);
        var valid = Input();
        var invalid = valid with { Address = valid.Address with { Id = Guid.Empty } };
        var key = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Send(client, HttpMethod.Post, "/api/v1/me/places", invalid, key)).StatusCode);
        Assert.Empty((await Read<SavedPlacePage>(await client.GetAsync("/api/v1/me/places"))).Items);
        var place = await Read<SavedPlace>(await Send(client, HttpMethod.Post, "/api/v1/me/places", valid, key));
        var path = "/api/v1/me/places/" + place.Id;
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Send(client, HttpMethod.Put, path, invalid with { Label = "مختلف" }, version: 1)).StatusCode);
        var unchanged = Assert.Single((await Read<SavedPlacePage>(await client.GetAsync("/api/v1/me/places"))).Items);
        Assert.Equal(place, unchanged);
        var updated = await Read<SavedPlace>(await Send(client, HttpMethod.Put, path,
            valid with { Kind = "work" }, version: 1));
        Assert.Equal(2, updated.Version);
        Assert.Equal("work", updated.Kind);
    }

    [PostgresFact]
    public async Task PlacesRequireRiderRoleAndMapFailuresAreExplicit()
    {
        await using var host = new IdentityTestHost(); await host.InitializeAsync(); using var client = host.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me/places")).StatusCode);
        await SignIn(host, client, "captain");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/me/places")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync("/api/v1/locations/search", new PlaceQuery("صنعاء"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/locations/search", new PlaceQuery(" "))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/locations/reverse", new GeoPoint(92, 44))).StatusCode);
    }
}
