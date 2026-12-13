using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Reporting;
using Nuqla.Domain.Reporting;

namespace Nuqla.Infrastructure.Reporting;

/// <summary>Only expired terminal artifacts are eligible; no directory scanning or
/// cleanup of queued/running work. Metadata remains available for audit.</summary>
public sealed class ExpiredReportArtifacts(DbContext db) : IExpiredReportArtifacts
{
    private IQueryable<ReportExport> Eligible(DateTimeOffset cutoff) =>
        db.Set<ReportExport>().Where(x => x.Status == ReportExportStatus.Ready &&
            x.ExpiresAt != null && x.ExpiresAt <= cutoff && x.ArtifactDeletedAt == null);

    public async Task<IReadOnlyList<ReportExport>> ReadExpiredAsync(DateTimeOffset cutoff, int take, CancellationToken ct) =>
        await Eligible(cutoff).AsNoTracking().OrderBy(x => x.ExpiresAt).ThenBy(x => x.Id).Take(take).ToListAsync(ct);

    public async Task<bool> MarkDeletedAsync(Guid id, DateTimeOffset cutoff, CancellationToken ct) =>
        await Eligible(cutoff).Where(x => x.Id == id).ExecuteUpdateAsync(
            setters => setters.SetProperty(x => x.ArtifactDeletedAt, cutoff), ct) == 1;
}
