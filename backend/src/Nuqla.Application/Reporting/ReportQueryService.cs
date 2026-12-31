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
        // Snapshot the exact validated values before the final asynchronous
        // authorization check. A provider-owned list must not change what
        // was validated or the cursor while that check is in progress.
        var validated = new List<ReportRow>(limit + 1);
        var previous = after;
        long bytes = 0;
        var metrics = 0;
        foreach (var row in page)
        {
            if (validated.Count >= limit + 1 || row is null || row.Id == Guid.Empty || (previous is { } p && row.Id.CompareTo(p) <= 0))
                throw new InvalidOperationException("Report source returned an invalid keyset order.");
            if (row.Label is null || row.Label.Length > ReportExportWorker.MaxCellChars ||
                row.Metrics is null || row.Metrics.Count > ReportExportWorker.MaxMetrics - metrics)
                throw new InvalidOperationException("Report source exceeded row limits.");
            var rowMetrics = new List<Metric>();
            bytes += 36 + System.Text.Encoding.UTF8.GetByteCount(row.Label);
            foreach (var metric in row.Metrics)
            {
                if (metrics >= ReportExportWorker.MaxMetrics || metric is null || metric.Key is null || metric.Unit is null ||
                    metric.Key.Length > ReportExportWorker.MaxCellChars || metric.Unit.Length > ReportExportWorker.MaxCellChars ||
                    !double.IsFinite(metric.Value) || rowMetrics.Any(m => m.Key == metric.Key && m.Unit == metric.Unit))
                    throw new InvalidOperationException("Report source returned an invalid metric.");
                bytes += 32 + System.Text.Encoding.UTF8.GetByteCount(metric.Key) + System.Text.Encoding.UTF8.GetByteCount(metric.Unit);
                if (bytes > ReportExportWorker.MaxBytes)
                    throw new InvalidOperationException("Report source exceeded page budget.");
                rowMetrics.Add(metric);
                metrics++;
            }
            if (bytes > ReportExportWorker.MaxBytes)
                throw new InvalidOperationException("Report source exceeded page budget.");
            validated.Add(row with { Metrics = rowMetrics.AsReadOnly() });
            previous = row.Id;
        }

        if (!await scope.AllowsAsync(actor, "queryReport", selection, ct)) throw AppFault.Forbidden();
        var items = validated.Take(limit).ToList().AsReadOnly();
        return new ReportRowPage(items, validated.Count > limit ? items[^1].Id.ToString("N") + "." + binding : null);
    }
}
