using System.Security.Cryptography;
using System.Text.Json;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.Application.Reporting;

/// <summary>Reads authorized report rows in ascending ID order with an exclusive keyset boundary.
/// Implementations must enforce selection, the exact ADM operation permission,
/// live session and resource scope in the source query, not after paging.
/// queryReport and createExport have independent grants: never infer one from the
/// other or accept a source-wide reporting permission. Other operations are invalid.</summary>
public interface IReportRows
{
    Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor, string operation, ReportSelection selection,
        Guid? after, int take, CancellationToken ct);
}

public sealed class ReportQueryService(IReportRows rows, IReportScope scope)
{
    public async Task<ReportRowPage> QueryAsync(AuthenticatedActor actor, ReportRequest request,
        string? cursor, int limit, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("adm-01.queryReport", StringComparer.Ordinal))
            throw AppFault.Forbidden();
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        ReportSelection selection;
        try
        {
            selection = new(request.Kind, request.From, request.To, request.ZoneId,
                request.CityId, request.CategoryId, request.PaymentMethodId, request.Status);
        }
        catch (ArgumentException) { throw AppFault.Invalid("مرشحات التقرير غير صحيحة"); }

        if (!await scope.AllowsAsync(actor, "queryReport", selection, ct)) throw AppFault.Forbidden();
        var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { actor.Id, actor.SessionId, Selection = selection })));
        Guid? after = null;
        if (cursor is not null)
        {
            if (cursor.Length != 97 || cursor[32] != '.' ||
                !Guid.TryParseExact(cursor[..32], "N", out var key) || key == Guid.Empty ||
                !string.Equals(cursor[33..], binding, StringComparison.Ordinal))
                throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            after = key;
        }

        var page = await rows.ReadAsync(actor, "queryReport", selection, after, limit + 1, ct);
        if (page is null || page.Count > limit + 1) throw new InvalidOperationException("Report source exceeded requested page size.");
        var previous = after;
        long bytes = 0;
        var metrics = 0;
        foreach (var row in page)
        {
            if (row is null || row.Id == Guid.Empty || (previous is { } p && row.Id.CompareTo(p) <= 0))
                throw new InvalidOperationException("Report source returned an invalid keyset order.");
            if (row.Label is null || row.Label.Length > ReportExportWorker.MaxCellChars ||
                row.Metrics is null || row.Metrics.Count > ReportExportWorker.MaxMetrics - metrics)
                throw new InvalidOperationException("Report source exceeded row limits.");
            metrics += row.Metrics.Count;
            bytes += 36 + System.Text.Encoding.UTF8.GetByteCount(row.Label);
            foreach (var metric in row.Metrics)
            {
                if (metric is null || metric.Key is null || metric.Unit is null ||
                    metric.Key.Length > ReportExportWorker.MaxCellChars || metric.Unit.Length > ReportExportWorker.MaxCellChars ||
                    !double.IsFinite(metric.Value))
                    throw new InvalidOperationException("Report source returned an invalid metric.");
                bytes += 32 + System.Text.Encoding.UTF8.GetByteCount(metric.Key) + System.Text.Encoding.UTF8.GetByteCount(metric.Unit);
                if (bytes > ReportExportWorker.MaxBytes)
                    throw new InvalidOperationException("Report source exceeded page budget.");
            }
            if (bytes > ReportExportWorker.MaxBytes)
                throw new InvalidOperationException("Report source exceeded page budget.");
            previous = row.Id;
        }

        if (!await scope.AllowsAsync(actor, "queryReport", selection, ct)) throw AppFault.Forbidden();
        var items = page.Take(limit).ToArray();
        return new ReportRowPage(items, page.Count > limit ? items[^1].Id.ToString("N") + "." + binding : null);
    }
}
