using Nuqla.Application.Common;
using Nuqla.Application.Identity;

namespace Nuqla.Application.Reporting;

public interface IPrivateReportArtifactReader
{
    Task<Stream?> OpenAsync(string key, CancellationToken ct);
}

public sealed record ReportDownload(Stream Content, string ContentType, string FileName);

/// <summary>For an authenticated download gateway, not a public/static file route.
/// A storage key or prior metadata response never grants access by itself.</summary>
public sealed class ReportDownloadService(IReportExportRepository repository,
    IReportScope scope, IPrivateReportArtifactReader reader, TimeProvider clock)
{
    public async Task<ReportDownload> OpenAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("adm-01.getExport", StringComparer.Ordinal))
            throw AppFault.Forbidden();
        var export = await repository.FindOwnedAsync(actor.Id, id, ct);
        if (export is null || !export.CanDownload(actor.Id, clock.GetUtcNow())) throw AppFault.Missing();
        if (!await scope.AllowsAsync(actor, "getExport", export.Selection, ct)) throw AppFault.Forbidden();
        var content = await reader.OpenAsync(export.ArtifactKey!, ct);
        if (content is null) throw AppFault.Missing();
        try
        {
            if (!export.CanDownload(actor.Id, clock.GetUtcNow())) throw AppFault.Missing();
            if (!await scope.AllowsAsync(actor, "getExport", export.Selection, ct)) throw AppFault.Forbidden();
            if (!export.CanDownload(actor.Id, clock.GetUtcNow())) throw AppFault.Missing();
            return new(content, export.Format == "csv" ? "text/csv; charset=utf-8" : "application/pdf",
                $"report-{export.Id:N}.{export.Format}");
        }
        catch { await content.DisposeAsync(); throw; }
    }
}
