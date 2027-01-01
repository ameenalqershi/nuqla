using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Contracts.V1;
using Nuqla.IntegrationTests.Qualification;

[assembly: HostingStartup(typeof(OperationWireEvidence))]

namespace Nuqla.IntegrationTests.Qualification;

/// <summary>
/// Independent response assertions over the existing genuine integration journeys.
/// Activated only by CI; records contract fields/rules, never actual response values or tokens.
/// </summary>
public sealed class OperationWireEvidence : IHostingStartup
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();
    private static readonly object Gate = new();
    private static readonly Dictionary<string, OperationSpec> Operations = OperationSpec.All.ToDictionary(o => o.Shape, StringComparer.Ordinal);
    public void Configure(IWebHostBuilder builder)
    {
        if (Environment.GetEnvironmentVariable("NUQLA_ADVERSARIAL_WIRE") is { Length: > 0 } file)
            builder.ConfigureServices(s => s.AddTransient<IStartupFilter>(_ => new Capture(file)));
    }

    private sealed class Capture(string file) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, invoke) =>
            {
                // A host can load this assembly twice; one record is enough.
                if (!context.Items.TryAdd(typeof(OperationWireEvidence), file) || !context.Request.Path.StartsWithSegments("/api/v1")) { await invoke(); return; }
                var original = context.Response.Body;
                using var buffer = new MemoryStream();
                context.Response.Body = new CaptureStream(original, buffer);
                try
                {
                    await invoke();
                    var endpoint = context.GetEndpoint() ?? context.Features.Get<IExceptionHandlerFeature>()?.Endpoint;
                    if (endpoint is RouteEndpoint route && route.RoutePattern.RawText is { } raw &&
                        Operations.TryGetValue(context.Request.Method + " " + OperationSpec.Normalize(raw), out var op))
                    {
                        var auth = context.RequestServices.GetService<IAuthenticationSchemeProvider>();
                        var scheme = auth == null ? null : (await auth.GetDefaultAuthenticateSchemeAsync())?.Name;
                        Record(file, op, context.Response.StatusCode, context.Response.ContentType, buffer.ToArray(), scheme);
                    }
                }
                finally { context.Response.Body = original; }
            });
            next(app);
        };
    }

    // Forward bytes immediately: a passive oracle must not change TestServer streaming or flushing.
    // The API pages are bounded, and the test response buffer is not exposed outside the test run.
    private sealed class CaptureStream(Stream target, MemoryStream captured) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => target.CanWrite;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => target.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => target.FlushAsync(cancellationToken);
        public override void Write(byte[] buffer, int offset, int count)
        { captured.Write(buffer, offset, count); target.Write(buffer, offset, count); }
        public override void Write(ReadOnlySpan<byte> buffer)
        { captured.Write(buffer); target.Write(buffer); }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        { captured.Write(buffer, offset, count); return target.WriteAsync(buffer, offset, count, cancellationToken); }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        { captured.Write(buffer.Span); return target.WriteAsync(buffer, cancellationToken); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private static void Record(string file, OperationSpec op, int status, string? media, byte[] body, string? scheme)
    {
        var errors = new List<string>(); string? expected = null;
        var success = status is >= 200 and < 300;
        var declared = op.Definition.GetProperty("responses").TryGetProperty(status.ToString(System.Globalization.CultureInfo.InvariantCulture), out var response);
        if (success)
        {
            if (!declared) errors.Add("success status not declared");
            else expected = op.SuccessSchema(status);
            if (status == 204 && body.Length != 0) errors.Add("204 response has a body");
        }
        else if (status is >= 400 and < 500)
        {
            if (!declared) errors.Add("client-error status not declared");
            if (declared && response.TryGetProperty("content", out var content) && content.TryGetProperty("application/problem+json", out _))
                expected = "Problem";
        }
        if (expected != null)
        {
            if (expected == "Problem" ? !(media?.StartsWith("application/problem+json", StringComparison.OrdinalIgnoreCase) ?? false)
                : !(media?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) ?? false))
                errors.Add("unexpected content type");
            try
            {
                using var doc = JsonDocument.Parse(body);
                errors.AddRange(Wire.Validate(expected, doc.RootElement));
                if (expected == "Problem" && doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("status", out var s) &&
                    s.TryGetInt32(out int value) && value != status) errors.Add("HTTP/Problem status disagreement");
            }
            catch (JsonException) { errors.Add("invalid or missing JSON"); }
            catch (InvalidOperationException) { errors.Add("response schema could not be evaluated"); }
        }
        // ReportingHttpTests explicitly uses the "test" authentication handler, which lacks
        // the real Problem-producing challenge/forbid handlers. Preserve its raw evidence,
        // but never label a 401/403 from that fake handler a confirmed production response defect.
        bool fixtureAuthDenial = scheme == "test" && status is 401 or 403;
        var line = JsonSerializer.Serialize(new { operation = op.Id, area = op.Area, status, success, schema = expected,
            authScheme = scheme, fixtureAuthDenial, errors });
        lock (Gate) File.AppendAllText(file, line + "\n");
    }
}
