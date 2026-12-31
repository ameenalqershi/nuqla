using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.Application.Reporting;

public interface IReportExportRepository
{
    void Add(ReportExport export);
    Task<ReportExport?> FindOwnedAsync(Guid ownerId, Guid id, CancellationToken ct);
}

/// <summary>Implementations must authorize the full data scope, including unfiltered queries.</summary>
public interface IReportScope
{
    Task<bool> AllowsAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct);

    /// <summary>The only city this person's reports read for the selection now; null when they read every city.</summary>
    Task<Guid?> ReachAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct) => Task.FromResult(selection.CityId);

    /// <summary>A finished file keeps the city it was made for, so its owner may read it only while
    /// they still reach that city. A job without a file yet holds no data.</summary>
    async Task<bool> AllowsExportAsync(AuthenticatedActor actor, ReportExport export, CancellationToken ct) =>
        await AllowsAsync(actor, "getExport", export.Selection, ct) && (export.Status != ReportExportStatus.Ready ||
            await ReachAsync(actor, export.Selection, ct) is not { } city || city == export.CityId);
}

/// <summary>Creates a private artifact locator, with access no longer than expiresAt.
/// A locator must not bypass current owner, session and resource authorization.</summary>
public interface IReportArtifactLinks
{
    Task<Uri> CreateReadLinkAsync(string artifactKey, DateTimeOffset expiresAt, CancellationToken ct);
}

public sealed class ReportExportService(IReportExportRepository repository, IReportScope scope,
    IReportArtifactLinks links, IIdempotentCommand commands, TimeProvider clock, IPdfReportRenderer? pdf = null)
{
    public async Task<ExportJob> CreateAsync(AuthenticatedActor actor, ReportRequest request, string key, CancellationToken ct)
    {
        Require(actor, "adm-01.createExport");
        ReportSelection selection;
        try
        {
            selection = new ReportSelection(request.Kind, request.From, request.To, request.ZoneId,
                request.CityId, request.CategoryId, request.PaymentMethodId, request.Status);
            if (request.ExportFormat is not ("csv" or "pdf"))
                throw new ArgumentException("Export format required.");
        }
        catch (ArgumentException) { throw AppFault.Invalid("مرشحات التقرير أو صيغة التصدير غير صحيحة"); }
        if (!await scope.AllowsAsync(actor, "createExport", selection, ct)) throw AppFault.Forbidden();
        return await commands.ExecuteAsync(actor.Id, "createExport", key, request, "report-export:" + actor.Id,
            () =>
            {
                // Inside the idempotent action: existing successful replays and
                // mismatched-key conflicts retain their original semantics.
                if (request.ExportFormat == "pdf" && pdf is null)
                    throw new AppFault(503, "report_format_unavailable", "تصدير PDF غير متاح حاليًا");
                var export = new ReportExport(actor.Id, selection, request.ExportFormat!);
                repository.Add(export);
                return Task.FromResult(Map(export, null));
            }, ct);
    }

    public async Task<ExportJob> GetAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        Require(actor, "adm-01.getExport");
        var export = await repository.FindOwnedAsync(actor.Id, id, ct);
        if (export is null || export.OwnerId != actor.Id) throw AppFault.Missing();
        if (!await scope.AllowsExportAsync(actor, export, ct)) throw AppFault.Forbidden();
        string? url = null;
        if (export.CanDownload(actor.Id, clock.GetUtcNow()))
        {
            var link = await links.CreateReadLinkAsync(export.ArtifactKey!, export.ExpiresAt!.Value, ct);
            if (!link.IsAbsoluteUri || link.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(link.UserInfo))
                throw new InvalidOperationException("Private artifact link must be HTTPS.");
            if (!await scope.AllowsExportAsync(actor, export, ct)) throw AppFault.Forbidden();
            if (export.CanDownload(actor.Id, clock.GetUtcNow())) url = link.AbsoluteUri;
        }
        return Map(export, url);
    }

    private static void Require(AuthenticatedActor actor, string permission)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains(permission, StringComparer.Ordinal))
            throw AppFault.Forbidden();
    }

    private static ExportJob Map(ReportExport export, string? url) =>
        new(export.Id, export.Status.ToString().ToLowerInvariant(), url, export.ExpiresAt);
}
