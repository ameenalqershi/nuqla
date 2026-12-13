using System.Globalization;
using System.Text;
using Nuqla.Application.Identity;
using Nuqla.Domain.Reporting;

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

public sealed class ReportExportWorker(IReportExportQueue queue, IReportExportAuthority authority,
    IReportScope scope, IReportRows rows, IPrivateReportArtifacts artifacts, TimeProvider clock)
{
    public const int MaxRows = 10_000;
    public const int MaxBytes = 8 * 1024 * 1024;
    private const int PageSize = 100;

    // A bounded CSV job. PDF jobs remain queued until a qualified renderer exists.
    public async Task<bool> RunNextCsvAsync(CancellationToken ct)
    {
        await using var work = await queue.ClaimNextAsync("csv", ct);
        if (work is null) return false;
        var export = work.Export;
        if (export.Format != "csv" || export.Status != ReportExportStatus.Running)
            throw new InvalidOperationException("Invalid export claim.");
        var actor = await ResolveAllowedAsync(export, ct);
        if (actor is null)
        {
            export.Fail();
            await work.CommitAsync(ct);
            return true;
        }

        using var buffer = new MemoryStream();
        using (var writer = new StreamWriter(buffer, new UTF8Encoding(false), 4096, leaveOpen: true))
        {
            await writer.WriteLineAsync("id,label,metric,value,unit".AsMemory(), ct);
            Guid? after = null;
            var count = 0;
            while (true)
            {
                var page = await rows.ReadAsync(actor, export.Selection, after, PageSize, ct);
                if (page.Count > PageSize) throw new InvalidOperationException("Invalid export page size.");
                foreach (var row in page)
                {
                    if (row.Id == Guid.Empty || (after.HasValue && row.Id.CompareTo(after.Value) <= 0))
                        throw new InvalidOperationException("Invalid export keyset order.");
                    after = row.Id;
                    if (++count > MaxRows) { export.Fail(); await work.CommitAsync(ct); return true; }
                    foreach (var metric in row.Metrics)
                    {
                        if (!double.IsFinite(metric.Value)) throw new InvalidOperationException("Nonfinite export metric.");
                        var line = string.Join(",", row.Id.ToString("D"), Cell(row.Label), Cell(metric.Key),
                            metric.Value.ToString("R", CultureInfo.InvariantCulture), Cell(metric.Unit));
                        if (Encoding.UTF8.GetByteCount(line) > MaxBytes)
                        { export.Fail(); await work.CommitAsync(ct); return true; }
                        await writer.WriteLineAsync(line.AsMemory(), ct);
                        await writer.FlushAsync(ct);
                        if (buffer.Length > MaxBytes) { export.Fail(); await work.CommitAsync(ct); return true; }
                    }
                }
                if (page.Count < PageSize) break;
            }
            await writer.FlushAsync(ct);
        }
        // Revocation while generating must prevent publication.
        if (await ResolveAllowedAsync(export, ct) is null)
        {
            export.Fail();
            await work.CommitAsync(ct);
            return true;
        }
        var now = clock.GetUtcNow();
        export.Complete(now, now.AddHours(1));
        await artifacts.WriteAsync(export.ArtifactKey!, buffer.ToArray(), ct);
        // If commit fails, no ready URL is issued. Retrying replaces the same private key.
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
