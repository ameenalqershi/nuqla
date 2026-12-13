using System.Net;
using Microsoft.Extensions.Configuration;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Geography;

public sealed class GoogleLocationProviderTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(respond(request));
    }
    private static GoogleLocationProvider Provider(Func<HttpRequestMessage, HttpResponseMessage> response) => new(
        new HttpClient(new Handler(response)), new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Maps:GoogleApiKey"] = "test-only" }).Build());
    [Fact]
    public async Task SearchUsesGoogleFieldsFiltersCountriesAndPreservesPaging()
    {
        var provider = Provider(request =>
        {
            Assert.Equal("places.googleapis.com", request.RequestUri!.Host);
            Assert.True(request.Headers.Contains("X-Goog-Api-Key"));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""
                {"places":[{"id":"sanaa","displayName":{"text":"صنعاء"},"formattedAddress":"صنعاء، اليمن","location":{"latitude":15.35,"longitude":44.2},"addressComponents":[{"types":["country"],"shortText":"YE"}]},{"id":"outside","addressComponents":[{"types":["country"],"shortText":"SA"}]}],"nextPageToken":"next"}
                """) };
        });
        var result = await provider.SearchAsync(new PlaceQuery("صنعاء"), null, 20, default);
        Assert.Single(result.Items); Assert.Equal("next", result.NextCursor);
        var repeated = await provider.SearchAsync(new PlaceQuery("صنعاء"), null, 20, default);
        Assert.Equal(result.Items[0].Id, repeated.Items[0].Id);
        _ = WireValidator.FromEmbeddedContract().Decode<AddressPage>(System.Text.Json.JsonSerializer.Serialize(result, ContractJson.CreateOptions()));
    }
    [Fact]
    public async Task EmptyResultsAndProviderFailureStayDistinct()
    {
        var empty = Provider(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        Assert.Empty((await empty.SearchAsync(new PlaceQuery("غير موجود"), null, 20, default)).Items);
        var failed = Provider(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        var fault = await Assert.ThrowsAsync<AppFault>(() => failed.SearchAsync(new PlaceQuery("صنعاء"), null, 20, default));
        Assert.Equal(503, fault.Status); Assert.Equal("maps_unavailable", fault.Code);
        var reverse = Provider(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"status\":\"ZERO_RESULTS\",\"results\":[]}") });
        Assert.Null(await reverse.ReverseAsync(new GeoPoint(15, 44), default));
    }
}
