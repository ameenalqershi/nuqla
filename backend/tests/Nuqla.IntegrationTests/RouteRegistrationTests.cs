using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using Nuqla.Contracts.V1;

public class RouteRegistrationTests
{
    [Fact]
    public async Task RegisteredVersionedRoutesMatchDeclaredImplementationStatus()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var resource = typeof(Health).Assembly.GetManifestResourceStream("Nuqla.OpenApi.V1")
            ?? throw new InvalidOperationException("Missing OpenAPI contract");
        using var contract = await JsonDocument.ParseAsync(resource);
        var actual = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => (e.RoutePattern.RawText ?? "").StartsWith("/api/v1/", StringComparison.Ordinal))
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                .Select(m => m.ToUpperInvariant() + " " + e.RoutePattern.RawText!.Replace("{id:guid}", "{id}", StringComparison.Ordinal)))
            .ToHashSet(StringComparer.Ordinal);
        var implemented = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in contract.RootElement.GetProperty("paths").EnumerateObject())
            foreach (var method in path.Value.EnumerateObject())
                if (method.Value.GetProperty("x-implementation-status").GetString() == "implemented")
                    implemented.Add(method.Name.ToUpperInvariant() + " " + path.Name);
        Assert.Equal(implemented.Order().ToArray(), actual.Order().ToArray());
        Assert.Contains("GET /api/v1/health", actual);
    }
}
