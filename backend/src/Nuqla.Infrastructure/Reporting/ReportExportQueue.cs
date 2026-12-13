using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Reporting;
using Nuqla.Domain.Reporting;

namespace Nuqla.Infrastructure.Reporting;

/// <summary>One isolated context per worker iteration. The transaction holds
/// the claimed row until commit; an interrupted iteration rolls back.</summary>
public sealed class ReportExportQueue(DbContext db) : IReportExportQueue
{
    public async Task<IReportExportWork?> ClaimNextAsync(string format, CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var export = await db.Set<ReportExport>().Where(x => x.Status == ReportExportStatus.Queued && x.Format == format)
                .OrderBy(x => x.Id).FirstOrDefaultAsync(ct);
            if (export is null) { await tx.DisposeAsync(); return null; }
            export.Start();
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException)
            {
                await tx.DisposeAsync();
                db.ChangeTracker.Clear();
                return null;
            }
            return new Work(db, tx, export);
        }
        catch { await tx.DisposeAsync(); db.ChangeTracker.Clear(); throw; }
    }

    private sealed class Work(DbContext db, IDbContextTransaction tx, ReportExport export) : IReportExportWork
    {
        public ReportExport Export => export;
        public async Task CommitAsync(CancellationToken ct)
        {
            if (export.Status is not (ReportExportStatus.Ready or ReportExportStatus.Failed))
                throw new InvalidOperationException("Export work must reach a terminal state.");
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        public async ValueTask DisposeAsync()
        {
            try { await tx.DisposeAsync(); }
            finally { db.ChangeTracker.Clear(); }
        }
    }
}
