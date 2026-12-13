using Microsoft.AspNetCore.Mvc.Testing;
using System.Net.Http.Json;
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
}
