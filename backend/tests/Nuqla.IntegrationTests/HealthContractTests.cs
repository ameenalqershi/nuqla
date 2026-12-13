using Microsoft.AspNetCore.Mvc.Testing;
using System.Net.Http.Json;
using System.Text.Json;
using System.Net;
using Nuqla.Contracts.V1;

public class HealthContractTests
{
    [Fact]
    public async Task HealthEndpointReturnsTypedContract()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var result = await client.GetFromJsonAsync<Health>("/api/v1/health");
        Assert.Equal("ok", result?.Status);
    }
    [Fact]
    public async Task UnknownRouteReturnsContractProblem()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/not-implemented");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = WireValidator.FromEmbeddedContract().Decode<Problem>(await response.Content.ReadAsStringAsync());
        Assert.Equal(404, problem.Status);
        Assert.Equal("http_404", problem.Code);
        Assert.False(string.IsNullOrWhiteSpace(problem.TraceId));
    }
}
