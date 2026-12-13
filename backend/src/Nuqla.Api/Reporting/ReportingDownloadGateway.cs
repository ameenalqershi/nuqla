using Nuqla.Api.Http;
using Nuqla.Application.Reporting;

namespace Nuqla.Api.Reporting;

/// <summary>Opt-in transport candidate for a private authenticated gateway.
/// Not part of the approved public operation manifest; deployment and client
/// integration require review. A locator is never a bearer capability.</summary>
public sealed class AuthenticatedReportLinks : IReportArtifactLinks
{
    public const string Prefix = "/private/report-exports/";
    private readonly Uri origin;

    public AuthenticatedReportLinks(Uri publicOrigin)
    {
        ArgumentNullException.ThrowIfNull(publicOrigin);
        if (!publicOrigin.IsAbsoluteUri || publicOrigin.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrEmpty(publicOrigin.Host) || !string.IsNullOrEmpty(publicOrigin.UserInfo) ||
            publicOrigin.AbsolutePath != "/" || !string.IsNullOrEmpty(publicOrigin.Query) ||
            !string.IsNullOrEmpty(publicOrigin.Fragment))
            throw new ArgumentException("An explicit HTTPS gateway origin is required.", nameof(publicOrigin));
        origin = publicOrigin;
    }

    public Task<Uri> CreateReadLinkAsync(string artifactKey, DateTimeOffset expiresAt, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var parts = artifactKey.Split('/');
        if (parts.Length != 3 || parts[0] != "report-exports" ||
            !Guid.TryParseExact(parts[1], "N", out var owner) || owner == Guid.Empty ||
            parts[2].Length != 36 || !Guid.TryParseExact(parts[2][..32], "N", out var id) || id == Guid.Empty ||
            parts[2][32..] is not (".csv" or ".pdf"))
            throw new ArgumentException("Invalid report artifact.", nameof(artifactKey));

        // Never disclose the owner, filesystem key, token or client-supplied host.
        // Expiration and authorization are checked against durable state on retrieval.
        return Task.FromResult(new Uri(origin, Prefix + id.ToString("D")));
    }
}

public static class ReportingDownloadGateway
{
    public static IEndpointRouteBuilder MapReportingDownloadGateway(this IEndpointRouteBuilder app)
    {
        app.MapGet(AuthenticatedReportLinks.Prefix + "{id:guid}",
            async (Guid id, HttpContext context, ReportDownloadService service, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "private, no-store";
                context.Response.Headers.XContentTypeOptions = "nosniff";
                context.Response.Headers["Referrer-Policy"] = "no-referrer";
                var download = await service.OpenAsync(ReportingEndpoints.Actor(context), id, ct);
                // The result owns the stream and serves it as an attachment, not inline.
                return Results.File(download.Content, download.ContentType, download.FileName,
                    enableRangeProcessing: false);
            }).ForOperation("getExport");
        return app;
    }
}
