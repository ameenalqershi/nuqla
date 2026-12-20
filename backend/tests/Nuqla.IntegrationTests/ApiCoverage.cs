using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

[assembly: HostingStartup(typeof(Nuqla.IntegrationTests.ApiCoverage))]

namespace Nuqla.IntegrationTests;

/// <summary>
/// Writes one line for every answer the API gives during the integration tests: the route, the method,
/// the status, and whether a session and an idempotency key came with the request. Read by
/// tools/verify-api-coverage.mjs. It runs only when NUQLA_API_COVERAGE names a file and
/// ASPNETCORE_HOSTINGSTARTUPASSEMBLIES names this assembly; the API itself is not changed.
/// </summary>
public sealed class ApiCoverage : IHostingStartup
{
    private static readonly object Gate = new();

    public void Configure(IWebHostBuilder builder)
    {
        if (Environment.GetEnvironmentVariable("NUQLA_API_COVERAGE") is not { Length: > 0 } file) return;
        builder.ConfigureServices(services => services.AddTransient<IStartupFilter>(_ => new Filter(file)));
    }

    private sealed class Filter(string file) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, call) =>
            {
                try { await call(); }
                finally { Write(file, context); }
            });
            next(app);
        };
    }

    private static void Write(string file, HttpContext context)
    {
        // An answer written by the exception handler has lost its endpoint; the handler keeps it.
        var matched = context.GetEndpoint() ?? context.Features.Get<IExceptionHandlerFeature>()?.Endpoint;
        if (matched is not RouteEndpoint endpoint) return;
        var line = JsonSerializer.Serialize(new
        {
            method = context.Request.Method,
            route = endpoint.RoutePattern.RawText,
            status = context.Response.StatusCode,
            session = context.Request.Headers.Authorization.Count > 0,
            key = context.Request.Headers.ContainsKey("Idempotency-Key"),
        });
        lock (Gate) File.AppendAllText(file, line + "\n");
    }
}
