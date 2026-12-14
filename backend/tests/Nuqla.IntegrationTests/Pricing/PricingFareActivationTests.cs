using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Pricing;
using Nuqla.Application.Pricing;

namespace Nuqla.IntegrationTests.Pricing;

public sealed class PricingFareActivationTests
{
    private static string[] Routes(WebApplication app) => ((IEndpointRouteBuilder)app).DataSources
        .SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()
        .Select(endpoint => endpoint.RoutePattern.RawText!).Order().ToArray();

    [Fact]
    public async Task OperationsAreExplicitAndValidationDoesNotPartiallyMapRoutes()
    {
        var builder = WebApplication.CreateBuilder();
        // Resolution-only: these tests check endpoint registration, not request execution.
        builder.Services.AddScoped<CoordinatedFareRequests>(_ =>
            throw new InvalidOperationException("No request should execute in this test"));
        await using var app = builder.Build();
        app.MapVerifiedFareRequests();
        Assert.Empty(Routes(app));
        Assert.Throws<ArgumentException>(() => app.MapVerifiedFareRequests("quoteFareOptions", "unknown"));
        Assert.Throws<ArgumentException>(() => app.MapVerifiedFareRequests("quoteFare", "quoteFare"));
        Assert.Empty(Routes(app));
        app.MapVerifiedFareRequests("quoteFareOptions");
        Assert.Equal(new[] { "/api/v1/fare-quotes/options" }, Routes(app));
        Assert.Throws<InvalidOperationException>(() =>
            app.MapVerifiedFareRequests("quoteFare", "quoteFareOptions"));
        Assert.Equal(new[] { "/api/v1/fare-quotes/options" }, Routes(app));
        app.MapVerifiedFareRequests("quoteFare");
        Assert.Equal(new[] { "/api/v1/fare-quotes", "/api/v1/fare-quotes/options" }, Routes(app));
    }

    [Fact]
    public async Task MissingCompositionDoesNotMapAnyFareOperation()
    {
        await using var app = WebApplication.CreateBuilder().Build();
        Assert.Throws<InvalidOperationException>(() => app.MapVerifiedFareRequests("quoteFareOptions"));
        Assert.Empty(Routes(app));
    }
}
