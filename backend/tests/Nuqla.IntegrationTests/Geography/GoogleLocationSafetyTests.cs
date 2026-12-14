using System.Net;
using Microsoft.Extensions.Configuration;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Geography;

namespace Nuqla.IntegrationTests.Geography;

public sealed class GoogleLocationSafetyTests
{
    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"error":{"message":"private-key"}}""")]
    [InlineData("""{"places":null}""")]
    [InlineData("""{"places":[null]}""")]
    [InlineData("""{"places":[{"addressComponents":{}}]}""")]
    [InlineData("""{"places":[{"addressComponents":[{"types":["country"],"shortText":"YE"}]}]}""")]
    [InlineData("""{"places":[{"addressComponents":[{"types":["country"],"shortText":"YE"},{"types":["country"],"shortText":"SA"}]}]}""")]
    [InlineData("""{"nextPageToken":null}""")]
    [InlineData("""{"nextPageToken":""}""")]
    [InlineData("""{"nextPageToken":"repeat"}""")]
    public async Task Malformed_search_is_unavailable_not_empty_or_internal_error(string json)
    {
        using var http = new HttpClient(new Handler(_ => Response(json)));
        var provider = new GoogleLocationProvider(http, Config());
        var ex = await Assert.ThrowsAsync<AppFault>(() =>
            provider.SearchAsync(new PlaceQuery("Sanaa"), "repeat", 20, default));
        Assert.Equal(503, ex.Status);
        Assert.Equal("maps_unavailable", ex.Code);
        Assert.DoesNotContain("private-key", ex.Message);
    }

    [Theory]
    [InlineData("91", "44")]
    [InlineData("15", "181")]
    [InlineData("1e999", "44")]
    [InlineData("\"15\"", "44")]
    [InlineData("null", "44")]
    public async Task Invalid_provider_coordinates_never_leave_search_boundary(string lat, string lon)
    {
        var body = "{\"places\":[{\"id\":\"sanaa\",\"displayName\":{\"text\":\"Sanaa\"},\"formattedAddress\":\"Yemen\",\"location\":{\"latitude\":" + lat + ",\"longitude\":" + lon + "},\"addressComponents\":[{\"types\":[\"country\"],\"shortText\":\"YE\"}]}]}";
        using var http = new HttpClient(new Handler(_ => Response(body)));
        var ex = await Assert.ThrowsAsync<AppFault>(() =>
            new GoogleLocationProvider(http, Config()).SearchAsync(new PlaceQuery("Sanaa"), null, 20, default));
        Assert.Equal(503, ex.Status);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"status":"OK","results":[]}""")]
    [InlineData("""{"status":"OK","results":[null]}""")]
    [InlineData("""{"status":"ZERO_RESULTS","results":[{}]}""")]
    [InlineData("""{"status":"REQUEST_DENIED","error_message":"private-key"}""")]
    [InlineData("""{"status":"OK","results":[{"address_components":[{"types":["country"],"short_name":"YE"}],"formatted_address":"Sanaa","place_id":"x","geometry":{"location":{"lat":15,"lng":181}}}]}""")]
    public async Task Malformed_reverse_is_unavailable_not_missing(string body)
    {
        using var http = new HttpClient(new Handler(_ => Response(body)));
        var fault = await Assert.ThrowsAsync<AppFault>(() =>
            new GoogleLocationProvider(http, Config()).ReverseAsync(new GeoPoint(15, 44), default));
        Assert.Equal(503, fault.Status);
        Assert.Equal("maps_unavailable", fault.Code);
        Assert.DoesNotContain("private-key", fault.Message);
    }

    [Fact]
    public async Task Valid_country_filter_and_provider_identity_remain_compatible()
    {
        using var http = new HttpClient(new Handler(request =>
            request.Method == HttpMethod.Post
                ? Response("""{"places":[{"id":"p1","displayName":{"text":"Sanaa"},"formattedAddress":"Sanaa, Yemen","location":{"latitude":15.35,"longitude":44.2},"addressComponents":[{"types":["country"],"shortText":"YE"}]},{"addressComponents":[{"types":["country"],"shortText":"SA"}]}],"nextPageToken":"next"}""")
                : Response("""{"status":"OK","results":[{"address_components":[{"types":["country"],"short_name":"SA"}]},{"address_components":[{"types":["country"],"short_name":"YE"}],"formatted_address":"Sanaa, Yemen","place_id":"p1","geometry":{"location":{"lat":15.35,"lng":44.2}}}]}""")));
        var provider = new GoogleLocationProvider(http, Config());
        var search = await provider.SearchAsync(new PlaceQuery("Sanaa"), null, 20, default);
        var address = Assert.Single(search.Items);
        var reverse = await provider.ReverseAsync(address.Point, default);
        Assert.NotNull(reverse);
        Assert.Equal(address.Id, reverse.Id);
        Assert.Equal(address.Point, reverse.Point);
        Assert.Equal("next", search.NextCursor);
    }

    [Fact]
    public async Task Missing_or_foreign_country_is_not_returned_as_a_Yemen_address()
    {
        using var http = new HttpClient(new Handler(_ => Response("""{"status":"OK","results":[{},{"address_components":[{"types":["country"],"short_name":"SA"}]}]}""")));
        Assert.Null(await new GoogleLocationProvider(http, Config()).ReverseAsync(new GeoPoint(15,44), default));
    }

    [Fact]
    public async Task External_timeout_and_caller_cancellation_are_distinct()
    {
        using var http = new HttpClient(new Handler(_ => throw new OperationCanceledException()));
        var provider = new GoogleLocationProvider(http, Config());
        Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() =>
            provider.SearchAsync(new PlaceQuery("Sanaa"), null, 20, default))).Status);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            provider.SearchAsync(new PlaceQuery("Sanaa"), null, 20, cts.Token));
    }

    private static IConfiguration Config() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string,string?> { ["Maps:GoogleApiKey"] = "private-key" }).Build();
    private static HttpResponseMessage Response(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request));
    }
}
