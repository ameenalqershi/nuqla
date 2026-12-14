using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Api.Composition;
using Nuqla.Api.Fleet;
using Nuqla.Api.Support;
using Nuqla.Application.Fleet;
using Nuqla.Application.Reporting;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Support;

namespace Nuqla.IntegrationTests;

/// <summary>
/// Qualification only: verify that the independently accepted catalog and inbox
/// backends can coexist without exposing their blocked operations. This does not
/// enable the candidate routes in Program or assert original-screen acceptance.
/// When activation is explicitly approved, qualify the actual default host.
/// </summary>
public sealed class SelectiveActivationTests
{
    private static readonly string[] CandidateIds =
        ["listCategories", "listNotifications", "readNotification"];

    [Fact]
    public async Task CandidateCompositionAddsExactlyThreeAuthorizedRoutesWithoutChangingDefaultHost()
    {
        using var resource = typeof(Health).Assembly.GetManifestResourceStream("Nuqla.OpenApi.V1")
            ?? throw new InvalidOperationException("Missing OpenAPI contract");
        using var contract = await JsonDocument.ParseAsync(resource);
        var declared = (from path in contract.RootElement.GetProperty("paths").EnumerateObject()
                        from method in path.Value.EnumerateObject()
                        select (Id: method.Value.GetProperty("operationId").GetString()!,
                            Route: method.Name.ToUpperInvariant() + " " + path.Name,
                            Implemented: method.Value.GetProperty("x-implementation-status").GetString() == "implemented"))
            .ToArray();
        var candidates = declared.Where(x => CandidateIds.Contains(x.Id, StringComparer.Ordinal)).ToArray();
        Assert.Equal(CandidateIds.Order().ToArray(), candidates.Select(x => x.Id).Order().ToArray());
        Assert.All(candidates, candidate => Assert.False(candidate.Implemented));

        // Inspect the actual current Program, rather than assuming a route count.
        await using var factory = new WebApplicationFactory<Program>();
        using var existingClient = factory.CreateClient();
        var existing = VersionedRoutes(factory.Services.GetRequiredService<EndpointDataSource>().Endpoints);
        Assert.Equal(declared.Where(x => x.Implemented).Select(x => x.Route).Order().ToArray(),
            existing.Order().ToArray());
        Assert.Empty(existing.Intersect(candidates.Select(x => x.Route), StringComparer.Ordinal));

        // Compose both proposed increments together; deliberately omit the
        // grouped Fleet and Support mappings, and do not register any workers.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration["ConnectionStrings:Nuqla"] = "";
        builder.AddNuqla();
        builder.Services.AddFleetCatalog();
        builder.Services.AddSupportRepository().AddSupportInbox();
        Assert.DoesNotContain(builder.Services, d => d.ServiceType == typeof(SupportTicketService)
            || d.ServiceType == typeof(NoticeBroadcastService)
            || d.ServiceType == typeof(AttachmentUploadService)
            || d.ServiceType == typeof(ISupportTripAuthority)
            || d.ServiceType == typeof(ISupportAssignmentAuthority)
            || d.ServiceType == typeof(ISupportPushProvider)
            || d.ServiceType == typeof(IPrivateAttachmentStorage)
            || d.ServiceType == typeof(INoticeAudienceAuthority)
            || d.ServiceType == typeof(ScopedFleetVehicleReader)
            || d.ServiceType == typeof(ScopedFleetCategoryCommand)
            || d.ServiceType == typeof(FleetVehicleReviewCommand)
            || d.ServiceType == typeof(ReportQueryService));
        await using var app = builder.Build();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseRouting();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.MapFleetCategoryCatalog();
        app.MapSupportOperations("listNotifications", "readNotification");

        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).ToArray();
        var added = VersionedRoutes(endpoints);
        Assert.Equal(candidates.Select(x => x.Route).Order().ToArray(), added.Order().ToArray());
        Assert.Equal(existing.Length + candidates.Length,
            existing.Concat(added).Distinct(StringComparer.Ordinal).Count());

        // Preserve the stronger GUID route constraint while matching the
        // OpenAPI path placeholder. Do not weaken it just for parity tests.
        Assert.Contains(endpoints.OfType<RouteEndpoint>(), e =>
            e.RoutePattern.RawText == "/api/v1/notifications/{id:guid}/read");

        await app.StartAsync();
        using var client = app.GetTestClient();
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/vehicle-categories")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/v1/notifications/{id}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/v1/notifications/not-a-guid/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/tickets")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/v1/notifications/preview", null)).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.PostAsync("/api/v1/notifications", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync("/api/v1/captains/me/vehicle", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync($"/api/v1/vehicle-categories/{id}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/v1/vehicles/{id}/decision", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/dashboard")).StatusCode);

        // The normal host remains unmodified. The candidate mappings above
        // are isolated to this test and no manifest changes are allowed here.
        Assert.Equal(HttpStatusCode.NotFound, (await existingClient.GetAsync("/api/v1/vehicle-categories")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await existingClient.GetAsync("/api/v1/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await existingClient.PostAsync($"/api/v1/notifications/{id}/read", null)).StatusCode);
    }

    private static string[] VersionedRoutes(IEnumerable<Microsoft.AspNetCore.Http.Endpoint> endpoints) =>
        endpoints.OfType<RouteEndpoint>()
            .Where(e => (e.RoutePattern.RawText ?? "").StartsWith("/api/v1/", StringComparison.Ordinal))
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                .Select(method => method.ToUpperInvariant() + " " +
                    e.RoutePattern.RawText!.Replace("{id:guid}", "{id}", StringComparison.Ordinal)))
            .ToArray();
}
