using System.Globalization;
using System.Text;
using Nuqla.Application.Identity;
using Nuqla.Domain.Reporting;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Reporting;

// Implementations must load current authority from trusted identity storage,
// never from a serialized request or the original session claims.
public interface IReportExportAuthority
{
    Task<AuthenticatedActor?> ResolveAsync(Guid ownerId, CancellationToken ct);
}

public interface IReportExportWork : IAsyncDisposable
{
    ReportExport Export { get; }
    Task CommitAsync(CancellationToken ct);
}

public interface IReportExportQueue
{
    // The claim and final transition share a transaction. Disposal without
    // commit rolls back the claim, so interrupted work remains retryable.
    Task<IReportExportWork?> ClaimNextAsync(string format, CancellationToken ct);
}

public interface IPrivateReportArtifacts
{
    // Replace atomically at the deterministic private key; not a public URL.
    Task WriteAsync(string key, ReadOnlyMemory<byte> content, CancellationToken ct);
}

/// <summary>Explicitly qualified renderer boundary. Implementations must handle Arabic
/// shaping, Unicode, pagination and licensed embedded fonts, with bounded output.
/// No default implementation is registered and this port is not a PDF engine.</summary>
public interface IPdfReportRenderer
{
    Task<ReadOnlyMemory<byte>> RenderAsync(ReportSelection selection, IReadOnlyList<ReportRow> rows,
        int maxBytes, CancellationToken ct);
}

public sealed class ReportExportWorker(IReportExportQueue queue, IReportExportAuthority authority,
    IReportScope scope, IReportRows rows, IPrivateReportArtifacts artifacts, TimeProvider clock,
    IPdfReportRenderer? pdf = null)
{
    public const int MaxRows = 10_000;
    public const int MaxBytes = 8 * 1024 * 1024;
    public const int MaxMetrics = 100_000;
    public const int MaxCellChars = 16_384;
    private const int PageSize = 100;

    public bool PdfAvailable => pdf is not null;
    public Task<bool> RunNextCsvAsync(CancellationToken ct) => RunNextAsync("csv", ct);
    public Task<bool> RunNextPdfAsync(CancellationToken ct) =>
        pdf is null ? Task.FromResult(false) : RunNextAsync("pdf", ct);

    private async Task<bool> RunNextAsync(string format, CancellationToken ct)
    {
        await using var work = await queue.ClaimNextAsync(format, ct);
        if (work is null) return false;
        var export = work.Export;
        if (export.Format != format || export.Status != ReportExportStatus.Running)
            throw new InvalidOperationException("Invalid export claim.");
        var actor = await ResolveAllowedAsync(export, ct);
        if (actor is null) return await FailAsync(work, ct);

        using var buffer = new MemoryStream();
        using var writer = new StreamWriter(buffer, new UTF8Encoding(false), 4096, leaveOpen: true);
        var pdfRows = new List<ReportRow>();
        if (format == "csv") await writer.WriteLineAsync("id,label,metric,value,unit".AsMemory(), ct);
        Guid? after = null;
        var count = 0;
        var metricCount = 0;
        long inputBytes = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (!await scope.AllowsAsync(actor, "createExport", export.Selection, ct))
                return await FailAsync(work, ct);
            var page = await rows.ReadAsync(actor, "createExport", export.Selection, after, PageSize, ct);
            if (page is null || page.Count > PageSize) return await FailAsync(work, ct);
            foreach (var row in page)
            {
                ct.ThrowIfCancellationRequested();
                if (row is null || row.Id == Guid.Empty || (after.HasValue && row.Id.CompareTo(after.Value) <= 0) ||
                    row.Label is null || row.Label.Length > MaxCellChars || row.Metrics is null)
                    return await FailAsync(work, ct);
                after = row.Id;
                if (++count > MaxRows || row.Metrics.Count > MaxMetrics - metricCount)
                    return await FailAsync(work, ct);
                metricCount += row.Metrics.Count;
                inputBytes += 36 + Encoding.UTF8.GetByteCount(row.Label);
                if (inputBytes > MaxBytes) return await FailAsync(work, ct);
                foreach (var metric in row.Metrics)
                {
                    ct.ThrowIfCancellationRequested();
                    if (metric is null || metric.Key is null || metric.Unit is null ||
                        metric.Key.Length > MaxCellChars || metric.Unit.Length > MaxCellChars ||
                        !double.IsFinite(metric.Value)) return await FailAsync(work, ct);
                    inputBytes += 32 + Encoding.UTF8.GetByteCount(metric.Key) + Encoding.UTF8.GetByteCount(metric.Unit);
                    if (inputBytes > MaxBytes) return await FailAsync(work, ct);
                    if (format == "csv")
                    {
                        var line = string.Join(",", row.Id.ToString("D"), Cell(row.Label), Cell(metric.Key),
                            metric.Value.ToString("R", CultureInfo.InvariantCulture), Cell(metric.Unit));
                        if (Encoding.UTF8.GetByteCount(line) > MaxBytes) return await FailAsync(work, ct);
                        await writer.WriteLineAsync(line.AsMemory(), ct);
                        await writer.FlushAsync(ct);
                        if (buffer.Length > MaxBytes) return await FailAsync(work, ct);
                    }
                }
                if (format == "pdf") pdfRows.Add(row with { Metrics = row.Metrics.ToArray() });
            }
            if (page.Count < PageSize) break;
        }

        ReadOnlyMemory<byte> content;
        if (format == "pdf")
        {
            content = await pdf!.RenderAsync(export.Selection, pdfRows.AsReadOnly(), MaxBytes, ct);
            // Minimal envelope check only; actual PDF correctness and Arabic
            // rendering require independent qualification of the configured engine.
            if (content.Length > MaxBytes || content.Length < 12 ||
                !content.Span.StartsWith("%PDF-"u8) ||
                content.Span[^Math.Min(32, content.Length)..].IndexOf("%%EOF"u8) < 0)
                return await FailAsync(work, ct);
        }
        else
        {
            await writer.FlushAsync(ct);
            content = buffer.ToArray();
        }

        // The same live session must still be authorized; a different session
        // is not allowed to publish data collected under the first session.
        var current = await ResolveAllowedAsync(export, ct);
        if (current is null || current.SessionId != actor.SessionId ||
            !await scope.AllowsAsync(actor, "createExport", export.Selection, ct))
            return await FailAsync(work, ct);
        var now = clock.GetUtcNow();
        export.Complete(now, now.AddHours(1));
        await artifacts.WriteAsync(export.ArtifactKey!, content, ct);
        await work.CommitAsync(ct);
        return true;
    }

    private static async Task<bool> FailAsync(IReportExportWork work, CancellationToken ct)
    {
        work.Export.Fail();
        await work.CommitAsync(ct);
        return true;
    }

    private async Task<AuthenticatedActor?> ResolveAllowedAsync(ReportExport export, CancellationToken ct)
    {
        var actor = await authority.ResolveAsync(export.OwnerId, ct);
        return actor is not null && actor.Id == export.OwnerId && actor.SessionId != Guid.Empty && actor.Role == "control" &&
            actor.Permissions.Contains("adm-01.createExport", StringComparer.Ordinal) &&
            await scope.AllowsAsync(actor, "createExport", export.Selection, ct) ? actor : null;
    }

    // Neutralize spreadsheet formulas in every textual cell, including leading whitespace.
    private static string Cell(string value)
    {
        if (value.Length > MaxBytes) throw new InvalidOperationException("Oversized export cell.");
        var trimmed = value.TrimStart();
        if (value.StartsWith('\t') || value.StartsWith('\r') || value.StartsWith('\n') ||
            (trimmed.Length > 0 && trimmed[0] is '=' or '+' or '-' or '@'))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
